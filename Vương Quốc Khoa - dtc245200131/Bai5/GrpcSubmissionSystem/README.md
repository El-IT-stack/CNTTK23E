# GrpcSubmissionSystem — EduSubmit gRPC (Bài 5 - Phần 3)

Tách hệ thống **EduSubmit** thành hai dịch vụ độc lập giao tiếp nội bộ bằng **gRPC (HTTP/2 + Protocol Buffers)**:
- **Biên ngoài (cửa trước):** `Submission.GrpcApi` (cổng `5000`) nhận yêu cầu REST/JSON từ máy khách bên ngoài, chuyển sang thông điệp Protobuf gọi dịch vụ chấm nội bộ và chuyển kết quả về JSON.
- **Bên trong (cửa sau):** `Grading.GrpcService` (cổng `5101`, HTTP/2) thực hiện nghiệp vụ chấm bài, lưu lịch sử (**BT1 `GetSubmissionHistory`**) và phát luồng thời gian thực (**BT2 `WatchSubmissions`**).
- **Máy khách nội bộ:** `Submission.GrpcClient` gọi trực tiếp gRPC ở cổng `5101`, đo kích thước gói tin JSON vs Protobuf và chạy **BT3** (đo 100 lần gọi trên socket).

---

## 1. Cấu trúc thư mục

```text
GrpcSubmissionSystem/
├─ GrpcSubmissionSystem.slnx
├─ .gitignore
├─ requests.http
├─ README.md
└─ src/
   ├─ Grading.GrpcService/                 (dịch vụ gRPC nội bộ · cổng 5101 · HTTP/2)
   │  ├─ Protos/grading.proto              (GradeSubmission + BT1 GetSubmissionHistory + BT2 WatchSubmissions)
   │  ├─ Protos/notification.proto         (BT4: thiết kế hợp đồng thông báo có enum NotificationKind)
   │  ├─ Services/GradingStore.cs          (kho lưu lịch sử in-memory + Channel cho server streaming)
   │  ├─ Services/GradingService.cs        (hiện thực GradingService.GradingServiceBase)
   │  ├─ Properties/launchSettings.json    (http://localhost:5101)
   │  ├─ appsettings.json                  (Kestrel Protocols = Http2)
   │  ├─ Grading.GrpcService.csproj        (Grpc.AspNetCore + GrpcServices="Server")
   │  └─ Program.cs
   ├─ Submission.GrpcApi/                  (REST API biên · cổng 5000 · gRPC Client)
   │  ├─ Properties/launchSettings.json    (http://localhost:5000)
   │  ├─ appsettings.json                  ("GradingUrl": "http://localhost:5101")
   │  ├─ Submission.GrpcApi.csproj         (Google.Protobuf, Grpc.Net.Client, Grpc.Tools + GrpcServices="Client")
   │  └─ Program.cs                        (DI GrpcChannel/Client, POST /api/submissions, GET history, POST /api/grading BT3)
   └─ Submission.GrpcClient/               (máy khách Console gọi gRPC trực tiếp + đo JSON/Protobuf + BT1/BT2/BT3)
      ├─ Submission.GrpcClient.csproj      (Google.Protobuf, Grpc.Net.Client, Grpc.Tools + GrpcServices="Client")
      └─ Program.cs
```

---

## 2. Thiết kế — Trả lời 5 câu hỏi thiết kế gRPC cho EduSubmit (Slide 50)

1. **Ranh giới:** `Submission.GrpcApi` là cổng REST ở biên ngoài phục vụ trình duyệt/REST Client bằng JSON; khi cần chấm bài, API này gọi nội bộ sang `Grading.GrpcService` qua gRPC. Vì người nộp cần nhận điểm ngay trong phản hồi nộp bài nên chọn **RPC đồng bộ về logic** (`await GradeSubmissionAsync`).
2. **Thủ tục:** Các tên RPC đều đặt bằng động từ rõ hành động:
   - `rpc GradeSubmission` (**Unary**): chấm 1 bài nộp và trả về 1 kết quả điểm.
   - `rpc GetSubmissionHistory` (**Unary — BT1**): lấy danh sách lịch sử chấm của 1 sinh viên (`repeated GradeRecord`).
   - `rpc WatchSubmissions` (**Server Streaming — BT2**): đăng ký 1 lần để nhận luồng bài vừa chấm của sinh viên đó.
3. **Thông điệp:**
   - `GradeSubmissionRequest`: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `answer_text = 4`.
   - `GradeSubmissionReply`: `submission_id = 1`, `score = 2`, `feedback = 3`, `grader = 4`.
   - `HistoryRequest` (`student_id = 1`) → `HistoryReply` (`student_id = 1`, `repeated GradeRecord records = 2`), trong đó `GradeRecord` giữ cố định thứ tự trường `1..6`.
4. **Lỗi và thời gian:**
   - Dữ liệu thiếu/sai ở gRPC (`student_id` rỗng) ném `RpcException(StatusCode.InvalidArgument, ...)`.
   - Mọi lời gọi nội bộ từ `Submission.GrpcApi` đều đặt **`deadline: 3 giây`** và truyền `httpContext.RequestAborted` để hủy nếu người dùng ngắt kết nối.
   - Khi `Grading.GrpcService` tắt hoặc quá hạn (`Unavailable` / `DeadlineExceeded`), `Submission.GrpcApi` bắt `RpcException` và trả về **`503 Service Unavailable`** thay vì để văng `500`.
5. **Kết nối:**
   - Tệp hợp đồng `grading.proto` chỉ có **một bản duy nhất** đặt tại `Grading.GrpcService/Protos/grading.proto`.
   - `Grading.GrpcService` khai báo `GrpcServices="Server"` lắng nghe HTTP/2 tại `http://localhost:5101`.
   - `Submission.GrpcApi` (đọc địa chỉ từ `appsettings.json` khóa `"GradingUrl"`, đăng ký `GrpcChannel` dạng Singleton trong DI) và `Submission.GrpcClient` cùng trỏ tới tệp `.proto` đó với `GrpcServices="Client"`.

---

## 3. Giải thích kỹ thuật (Tiêu chí 3 — Slide 63)

### 3.1. Vì sao khai báo `GrpcServices="Server"` và `GrpcServices="Client"` từ cùng một tệp `.proto`?
- Khi `dotnet build` chạy `Grpc.Tools`, cả hai phía đều sinh các lớp message (`GradeSubmissionRequest`, `GradeSubmissionReply`...) để đóng gói/mở gói Protobuf giống hệt nhau.
- `Grading.GrpcService` dùng `GrpcServices="Server"` để chỉ sinh lớp trừu tượng `GradingService.GradingServiceBase` cho dịch vụ kế thừa và `override` các thủ tục RPC.
- `Submission.GrpcApi` và `Submission.GrpcClient` dùng `GrpcServices="Client"` để chỉ sinh client stub `GradingService.GradingServiceClient` dùng để gọi thủ tục từ xa (không sinh mã server thừa).
- Dùng **một tệp `.proto` chung** đảm bảo an toàn kiểu ngay lúc biên dịch: nếu đổi tên thủ tục hay kiểu trường mà một bên chưa cập nhật thì `dotnet build` báo lỗi ngay thay vì lỗi âm thầm lúc chạy.

### 3.2. Phân biệt API hướng máy khách (bên ngoài) và API nội bộ (bên trong)
- **API hướng máy khách (`Submission.GrpcApi` — REST/JSON, cổng `5000`):** Hướng tới trình duyệt, điện thoại, REST Client hoặc bên thứ ba; ưu tiên chuẩn HTTP/1.1 dễ đọc, dễ gỡ lỗi bằng công cụ web, ẩn cấu trúc bên trong và kiểm soát xác thực/lỗi HTTP rõ ràng (`400`, `503`).
- **API nội bộ (`Grading.GrpcService` — gRPC/Protobuf, cổng `5101`):** Giao tiếp giữa các dịch vụ phía sau tường lửa; trình duyệt không gọi trực tiếp được (HTTP/1.1 gửi tới cổng `5101` bị từ chối với `400`). Ưu tiên hiệu năng cao, gói tin nhị phân gọn, kiểm tra kiểu lúc biên dịch và hỗ trợ streaming.
- **Nguyên tắc:** Không dùng gRPC để thay thế REST ở cửa trước; hệ thống phân tán kết hợp **REST/GraphQL ở biên ngoài** và **gRPC ở bên trong**.

### 3.3. Sửa lỗi thực tế của code giáo trình khi thiếu `answerText` (Slide 59)
- Trong Protobuf C#, thuộc tính kiểu `string` không chấp nhận giá trị `null` (gán `AnswerText = null` sẽ ném `ArgumentNullException` làm API trả `500`).
- Trong `Submission.GrpcApi/Program.cs`, đã khai báo `SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText)` và kiểm tra tường minh `if (request.AnswerText is null)` để trả **`400 Bad Request`** (`{"error":"Thieu answerText (chuoi Protobuf khong nhan null)."}`) trước khi tạo `GradeSubmissionRequest`.

### 3.4. Bảng số đo thực tế JSON vs Protobuf và giải thích

#### A. Đo kích thước nội dung 1 yêu cầu và 1 phản hồi (`Submission.GrpcClient`)
*(Câu trả lời 60 ký tự: `"gRPC dung hop dong .proto de tao client stub va server stub."`)*

| Thành phần | REST / JSON | gRPC / Protobuf (`CalculateSize() + 5 B khung`) | Tỷ lệ gRPC / REST |
|---|---:|---:|---:|
| Yêu cầu (`Request`) | **134 B** | **79 B** | **59.0%** |
| Phản hồi (`Reply`) | **127 B** | **84 B** | **66.1%** |
| **Tổng 1 lượt gọi** | **261 B** | **163 B** | **62.5%** |

*Protobuf hex của yêu cầu:* `08E90710011A055356303031223C67525043...`

#### B. BT3 — Đo 100 lần gọi thực tế trên socket (`SocketsHttpHandler.ConnectCallback`, `SV="BENCH"`)

| Đường gọi (100 lần liên tiếp) | Gửi (byte) | Nhận (byte) | Tổng trên socket (byte) | Thời gian (cùng máy) |
|---|---:|---:|---:|---:|
| REST `POST http://localhost:5000/api/grading` | 27 200 B | 29 000 B | **56 200 B** | **47.56 ms** |
| gRPC `Grading.GrpcService` (`:5101`) | 32 390 B | 11 668 B | **44 058 B** | **58.06 ms** |
| **Tỷ lệ gRPC / REST** | — | — | **78.4%** | Chậm hơn nhẹ trên localhost |

**Giải thích nguyên nhân:**
- **Về kích thước:** Protobuf không gửi tên trường (`"submissionId"`, `"assignmentId"`, `"answerText"`, `"feedback"`...) mà chỉ mã hóa bằng số thứ tự trường + kiểu dữ liệu nên phần nội dung nhỏ hơn rõ rệt (**59%–62.5%**). Khi tính cả khung và header HTTP/2 trên 100 lượt gọi socket, khoảng cách thu hẹp lại còn **78.4%** (`44 058 B` so với `56 200 B`) nhưng gRPC vẫn tiết kiệm đáng kể băng thông (đặc biệt chiều nhận từ server nhờ nén header HPACK).
- **Về thời gian:** Với gói tin nhỏ chạy tuần tự trên cùng máy `localhost` (độ trễ mạng gần bằng 0), gRPC không nhanh hơn REST (`58.06 ms` vs `47.56 ms`) vì chi phí đóng khung HTTP/2 và đường ống gRPC. Lợi thế tốc độ của gRPC chỉ thể hiện rõ qua mạng thật có độ trễ, tải song song (multiplexing nhiều luồng trên 1 kết nối TCP), thông điệp lớn hoặc streaming.

### 3.5. BT2 (`WatchSubmissions`) — Khác biệt khi gỡ lỗi Server Streaming so với Unary
- Với **Unary**, vòng đời lời gọi chỉ có 1 điểm bắt đầu và 1 điểm kết thúc (`await client.GradeSubmissionAsync(...)`); lỗi chỉ xuất hiện tại lệnh gọi đó.
- Với **Server Streaming**, kết nối được giữ mở kéo dài và nhận dữ liệu liên tục trong vòng `await foreach (var r in call.ResponseStream.ReadAllAsync(ct))`. Khi gỡ lỗi phải đặt breakpoint **bên trong thân vòng `await foreach`**, theo dõi log đồng thời ở cả hai phía (mở luồng / ghi từng phần tử / đóng luồng trong `finally`), và lưu ý lỗi mạng, `DeadlineExceeded` hay `Cancelled` có thể xảy ra **giữa chừng** sau khi đã nhận được một số phần tử trước đó.

### 3.6. BT4 — Thiết kế `Protos/notification.proto`
Tệp [notification.proto](./src/Grading.GrpcService/Protos/notification.proto) định nghĩa `NotificationService` với 2 thủ tục và `enum NotificationKind`:
- `rpc SendNotification (SendNotificationRequest) returns (SendNotificationReply)` — chọn **Unary** vì dịch vụ gọi gửi một thông báo đơn lẻ và cần xác nhận chắc chắn đã tiếp nhận (kèm `notification_id`).
- `rpc WatchNotifications (WatchNotificationsRequest) returns (stream Notification)` — chọn **Server Streaming** vì máy khách chỉ mở 1 luồng cho 1 sinh viên rồi nhận liên tục nhiều thông báo mới khi sự kiện phát sinh mà không cần gọi lặp.
- `enum NotificationKind` đặt giá trị đầu tiên `NOTIFICATION_KIND_UNSPECIFIED = 0` theo chuẩn proto3 để tương thích ngược khi máy khách cũ chưa đặt trường này.

---

## 4. Hướng dẫn biên dịch và chạy (3 cửa sổ)

```powershell
# Biên dịch toàn bộ Solution
cd GrpcSubmissionSystem
dotnet build GrpcSubmissionSystem.slnx
```

- **Cửa sổ 1 — Dịch vụ chấm gRPC (cổng `5101`):**
  ```powershell
  dotnet run --project src/Grading.GrpcService --urls http://localhost:5101
  ```
- **Cửa sổ 2 — REST API biên (cổng `5000`):**
  ```powershell
  dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000
  ```
- **Cửa sổ 3 — Gửi bài qua REST (PowerShell hoặc `requests.http`) hoặc chạy `Submission.GrpcClient`:**
  ```powershell
  # Gửi bài qua REST API biên
  Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'

  # Chạy máy khách gRPC trực tiếp (đo JSON/Protobuf + BT1 + BT2 + BT3)
  dotnet run --project src/Submission.GrpcClient -- http://localhost:5101 http://localhost:5000
  ```

---

## 5. Ảnh minh chứng chạy thực tế

**Cửa sổ 1 — Dịch vụ chấm nội bộ `Grading.GrpcService` (cổng `5101`, HTTP/2):**

![Grading.GrpcService chạy trên cổng 5101](./anh/grading-service.png)

**Cửa sổ 2 — REST API biên `Submission.GrpcApi` (cổng `5000`):**

![Submission.GrpcApi chạy trên cổng 5000](./anh/submission-api.png)

---

## 6. Bảng phá thử EduSubmit gRPC (Dự đoán trước — Chạy thật — Giải thích)

| Thao tác | Dự đoán trước khi chạy | Kết quả thật (đã chạy / đối chiếu) | Giải thích |
|---|---|---|---|
| Tắt `Grading.GrpcService` (`:5101`) rồi gửi `POST /api/submissions` tới `:5000` | API biên bắt `RpcException` và trả `503 Service Unavailable` | `STATUS: 503`, `title: "Dich vu cham bai khong phan hoi"`, `detail: "gRPC DeadlineExceeded: "` (hoặc `Unavailable`) | Dịch vụ nội bộ chết; API biên chuyển lỗi gRPC thành HTTP `503` rõ ràng thay vì `500`. |
| Gửi `POST /api/submissions` thiếu `answerText` | Trước khi sửa: lỗi `500 ArgumentNullException`; sau khi sửa: `400 Bad Request` | `STATUS: 400`, `{"error":"Thieu answerText (chuoi Protobuf khong nhan null)."}` | Chuỗi Protobuf không nhận `null`; đã kiểm tra đầu vào ở API biên để trả `400`. |
| Gửi JSON hỏng cú pháp (`{"assignmentId":1, broken`) | Lỗi `400 Bad Request` ở tầng đọc JSON | `STATUS: 400` (`BadHttpRequestException` / `JsonReaderException`) | Minimal API từ chối thân JSON không hợp lệ trước khi vào handler. |
| Gửi `POST /api/submissions` với `Content-Type: text/plain` | Lỗi `415 Unsupported Media Type` | `STATUS: 415` | Model binding JSON yêu cầu `Content-Type: application/json`. |
| Gửi `GET /api/submissions` | Lỗi `405 Method Not Allowed` | `STATUS: 405` | Chỉ ánh xạ `MapPost("/api/submissions", ...)`. |
| Gọi HTTP/1.1 `GET http://localhost:5101/` | Lỗi `400` vì dịch vụ chấm chỉ nói HTTP/2 | `STATUS: 400` | Dịch vụ nội bộ `Grading.GrpcService` cấu hình HTTP/2 only, không phục vụ trình duyệt. |
| Gọi BT1 `GetSubmissionHistory` với `student_id = ""` | Máy chủ gRPC trả `InvalidArgument` | `Loi RPC: InvalidArgument - Thieu student_id.` | Thủ tục gRPC kiểm tra `string.IsNullOrWhiteSpace(request.StudentId)` và ném `RpcException`. |
| Khai báo nhầm `GrpcServices="Server"` trong `Submission.GrpcApi.csproj` | Lỗi biên dịch do không sinh lớp `GradingServiceClient` | Lỗi build C# (`GradingServiceClient` không tồn tại) | `GrpcServices="Server"` chỉ sinh `GradingServiceBase`, không sinh client stub. |
