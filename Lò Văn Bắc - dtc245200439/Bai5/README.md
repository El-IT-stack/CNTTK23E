# Bài 5: Giao tiếp giữa các dịch vụ với gRPC (CalcGrpc & EduSubmit gRPC)

## 1. Cấu trúc thư mục

```text
.
├── .gitignore
├── README.md
├── requests.http
├── CalcGrpc/
│   ├── CalcGrpc.slnx
│   └── src/
│       ├── CalcGrpcService/            # Máy chủ gRPC Calculator (cổng 5200, HTTP/2)
│       │   ├── Protos/calculator.proto
│       │   ├── Services/CalculatorService.cs
│       │   ├── appsettings.json
│       │   └── Program.cs
│       └── CalcGrpcClient/             # Máy khách console thử unary, lỗi, deadline, hủy, streaming
│           └── Program.cs
└── GrpcSubmissionSystem/
    ├── GrpcSubmissionSystem.slnx
    ├── Protos/notification.proto       # BT4: Thiết kế hợp đồng NotificationService
    └── src/
        ├── Grading.GrpcService/        # Dịch vụ chấm bài nội bộ gRPC (cổng 5101, HTTP/2)
        │   ├── Protos/grading.proto
        │   ├── Services/SubmissionStore.cs
        │   ├── Services/GradingService.cs
        │   ├── appsettings.json
        │   └── Program.cs
        ├── Submission.GrpcApi/         # Cổng REST ngoài (cổng 5000) -> gọi gRPC (:5101)
        │   ├── appsettings.json
        │   └── Program.cs
        └── Submission.GrpcClient/      # Máy khách gRPC trực tiếp + đo JSON/Protobuf + BT1, BT2, BT3
            └── Program.cs
```

---

## 2. Hướng dẫn build và chạy kiểm thử

### 2.1. Phần 2 — `CalcGrpc`

```powershell
dotnet build CalcGrpc/CalcGrpc.slnx

# Terminal 1 (Máy chủ gRPC)
dotnet run --project CalcGrpc/src/CalcGrpcService --urls http://localhost:5200

# Terminal 2 (Máy khách console: 4 phép tính + Sqrt + Countdown + MultiplicationTable streaming)
dotnet run --project CalcGrpc/src/CalcGrpcClient -- http://localhost:5200
```

### 2.2. Phần 3 — `GrpcSubmissionSystem` (EduSubmit gRPC)

```powershell
dotnet build GrpcSubmissionSystem/GrpcSubmissionSystem.slnx

# Terminal 1 (Dịch vụ chấm bài nội bộ gRPC)
dotnet run --project GrpcSubmissionSystem/src/Grading.GrpcService --urls http://localhost:5101

# Terminal 2 (API REST cổng ngoài)
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcApi --urls http://localhost:5000

# Terminal 3 (Gửi bài qua REST hoặc chạy requests.http)
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'

# Terminal 3 (Chạy máy khách gRPC trực tiếp: đo JSON/Protobuf + BT1 + BT2 + BT3)
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcClient -- http://localhost:5101 http://localhost:5000
```

---

## 3. Giải thích thiết kế EduSubmit gRPC

### 3.1. Năm câu hỏi thiết kế gRPC (tự diễn giải)

1. **Ranh giới (Ai gọi ai? Nội bộ hay bên ngoài? Có cần chờ kết quả?)**:
   - `Submission.GrpcApi` (cổng `5000`) là API hướng máy khách (cửa trước), nhận JSON từ trình duyệt, REST Client hoặc ứng dụng di động.
   - `Grading.GrpcService` (cổng `5101`) là dịch vụ nội bộ nằm phía sau, chỉ giao tiếp qua HTTP/2 + Protobuf và không mở trực tiếp cho trình duyệt.
   - Khi sinh viên nộp bài qua `POST /api/submissions`, API cần điểm và nhận xét ngay để trả về cho người dùng nên sử dụng RPC đồng bộ về logic (`await gradingClient.GradeSubmissionAsync(...)`).
2. **Thủ tục (Tên rpc và kiểu gọi)**:
   - Các thủ tục đặt tên theo động từ mô tả hành động:
     - `GradeSubmission` (unary: 1 yêu cầu chấm bài -> 1 kết quả điểm/nhận xét).
     - `GetSubmissionHistory` (unary - BT1: 1 `student_id` -> 1 danh sách `GradeRecord`).
     - `WatchSubmissions` (server streaming - BT2: 1 đăng ký theo `student_id` -> luồng `GradeRecord` đẩy về theo thời gian thực khi có bài mới được chấm).
3. **Thông điệp (Cấu trúc trường, kiểu và số thứ tự)**:
   - `GradeSubmissionRequest`: `submission_id = 1` (`int32`), `assignment_id = 2` (`int32`), `student_id = 3` (`string`), `answer_text = 4` (`string`).
   - `GradeSubmissionReply`: `submission_id = 1` (`int32`), `score = 2` (`int32`), `feedback = 3` (`string`), `grader = 4` (`string`).
   - BT1 & BT2 dùng `HistoryRequest` (`student_id = 1`), `HistoryReply` (`student_id = 1`, `repeated GradeRecord records = 2`), `WatchRequest` (`student_id = 1`) và `GradeRecord` (`submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `score = 4`, `feedback = 5`, `graded_at = 6`).
   - Số thứ tự trường là định danh nhị phân đi trên dây mạng; sau khi phát hành không được tự ý đổi số hay đổi kiểu.
4. **Lỗi và thời gian (StatusCode, Deadline, Hủy)**:
   - Mọi lời gọi gRPC từ `Submission.GrpcApi` sang `Grading.GrpcService` đều đặt `deadline: DateTime.UtcNow.AddSeconds(3)` và truyền `httpContext.RequestAborted` vào `cancellationToken` để tự hủy nếu người dùng ngắt kết nối.
   - Khi dịch vụ chấm bị tắt, sai cổng hoặc quá hạn 3 giây, `RpcException` được bắt lại và chuyển thành `503 Service Unavailable` rõ ràng thay vì để văng `500`.
   - Lỗi dữ liệu đầu vào (như `student_id` rỗng trong `GetSubmissionHistory`, chia 0 trong `Divide`, căn bậc hai số âm trong `Sqrt`) ném `RpcException` với `StatusCode.InvalidArgument`.
5. **Kết nối (Địa chỉ dịch vụ, vị trí `.proto`, bên Server/Client)**:
   - Địa chỉ dịch vụ chấm được cấu hình trong `appsettings.json` qua khóa `"GradingUrl": "http://localhost:5101"` (tránh ghi cứng địa chỉ trong code).
   - `GrpcChannel` và `GradingService.GradingServiceClient` được đăng ký `AddSingleton` trong DI của `Submission.GrpcApi` để tái sử dụng kết nối HTTP/2 giữa nhiều request.
   - Chỉ có một bản hợp đồng `Protos/grading.proto` đặt tại `Grading.GrpcService`; cả `Submission.GrpcApi` và `Submission.GrpcClient` cùng trỏ tới tệp này qua đường dẫn tương đối `..\Grading.GrpcService\Protos\grading.proto`.

### 3.2. Vì sao dùng một tệp `.proto` với `GrpcServices="Server"` và `GrpcServices="Client"`?

- **Một nguồn chân lý duy nhất (Single Source of Truth)**: Hợp đồng `.proto` định nghĩa tên thủ tục, kiểu dữ liệu và số thứ tự trường tại một nơi duy nhất. Nếu sửa `.proto`, cả hai phía đều tự sinh lại mã C# khi `dotnet build` và phát hiện lệch hợp đồng ngay lúc biên dịch (ví dụ lỗi `CS0115: no suitable method found to override`).
- **`GrpcServices="Server"`** (dùng ở `Grading.GrpcService` và `CalcGrpcService`): `Grpc.Tools` sinh các lớp message + lớp cơ sở trừu tượng `GradingService.GradingServiceBase` để dịch vụ kế thừa (`override`) và cài đặt nghiệp vụ. Không sinh `Client`.
- **`GrpcServices="Client"`** (dùng ở `Submission.GrpcApi`, `Submission.GrpcClient` và `CalcGrpcClient`): `Grpc.Tools` sinh các lớp message + lớp stub `GradingService.GradingServiceClient` để gọi qua `GrpcChannel`. Không sinh `Base`, tránh nhầm lẫn vai trò.
- Lưu ý: `Submission.GrpcApi` là một Web API nhưng lại khai báo `GrpcServices="Client"` và cài bộ gói máy khách (`Google.Protobuf`, `Grpc.Net.Client`, `Grpc.Tools`) vì nó đóng vai trò là **bên gọi gRPC** vào `Grading.GrpcService`.

### 3.3. Phân biệt API hướng máy khách (REST/GraphQL) và API nội bộ (gRPC)

| Tiêu chí | API hướng máy khách (`Submission.GrpcApi` - REST) | API nội bộ (`Grading.GrpcService` - gRPC) |
|---|---|---|
| Đối tượng gọi | Trình duyệt, di động, PowerShell, REST Client | Dịch vụ nội bộ sau tường lửa (`Submission.GrpcApi`, worker) |
| Giao thức | HTTP/1.1 hoặc HTTP/2 | Bắt buộc HTTP/2 (ghép kênh, nén header HPACK) |
| Định dạng dữ liệu | JSON văn bản (dễ đọc, dễ gỡ lỗi thủ công) | Protobuf nhị phân (nhỏ gọn, tuần tự hóa nhanh) |
| Hợp đồng & kiểm tra kiểu | OpenAPI / JSON kiểm tra lúc chạy (runtime) | Tệp `.proto`, sinh mã và kiểm tra lúc biên dịch |
| Streaming & hủy | Hạn chế (cần SSE/SignalR/WebSocket riêng) | Hỗ trợ sẵn unary, server/client/bidi streaming + deadline |
| Kết hợp trong EduSubmit | Giữ cửa trước ở cổng `5000`, kiểm tra JSON và đổi sang DTO | Lo chấm điểm, lưu lịch sử, đẩy luồng ở cổng `5101` |

---

## 4. Số đo JSON (REST) so với Protobuf (gRPC) và giải thích

### 4.1. Đo kích thước nội dung một gói tin (`Submission.GrpcClient` chạy thật)

Dữ liệu thử nghiệm: `submissionId = 1001`, `assignmentId = 1`, `studentId = "SV001"`, `answerText = "gRPC dung hop dong .proto de tao client stub va server stub."` (60 ký tự).

| Thành phần | REST / JSON | gRPC / Protobuf (gồm 5 byte khung gRPC) | Tỉ lệ Protobuf / JSON |
|---|---|---|---|
| Nội dung yêu cầu (Request) | `134 B` | `79 B` (`74 B` payload + `5 B` khung) | `59,0%` (nhỏ hơn `41,0%`) |
| Nội dung phản hồi (Reply) | `127 B` | `84 B` (`79 B` payload + `5 B` khung) | `66,1%` (nhỏ hơn `33,9%`) |
| Tổng 1 cặp Request + Reply | `261 B` | `163 B` | `62,5%` (nhỏ hơn `37,5%`) |

Chuỗi byte Protobuf (hex) của yêu cầu:
`08E90710011A055356303031223C675250432064756E6720686F7020646F6E67202E70726F746F2064652074616F20636C69656E7420737475622076612073657276657220737475622E`

### 4.2. BT3 — Đo 100 lần gọi liên tiếp trên socket thật (`SocketsHttpHandler.ConnectCallback`)

Cả hai đường đều sử dụng `studentId = "BENCH"` để bỏ qua ghi console/lịch sử và gọi cùng logic chấm điểm (`POST http://localhost:5000/api/grading` cho REST và `GradeSubmission` tại `http://localhost:5101` cho gRPC):

| Tiêu chí (100 lần gọi) | REST / JSON (`:5000/api/grading`) | gRPC / Protobuf (`:5101`) | Ghi chú |
|---|---|---|---|
| Byte gửi trên socket | `27.200 B` | `32.390 B` | gRPC mang thêm khung HTTP/2 DATA/HEADERS + gRPC status |
| Byte nhận trên socket | `29.000 B` | `11.651 B` | Nén header HPACK giúp chiều trả về gọn hơn rõ rệt |
| Tổng byte qua mạng | `56.200 B` | `44.041 B` | gRPC chỉ bằng **`78,4%`** dung lượng REST (tiết kiệm `21,6%`) |
| Thời gian 100 lần (cùng máy) | `34 ms` | `42 ms` | Trên loopback cùng máy với gói tin nhỏ, gRPC không nhanh hơn |

**Giải thích**:
1. **Vì sao payload Protobuf nhỏ hơn (~59–62%)?** JSON lặp lại tên trường (`"submissionId"`, `"assignmentId"`, `"studentId"`, `"answerText"`) ở mọi gói tin dưới dạng văn bản. Protobuf chỉ gửi **số thứ tự trường + wire type** (1 byte tag) và giá trị nhị phân (varint cho số nguyên, độ dài + UTF-8 cho chuỗi). Phần nội dung câu trả lời 60 ký tự chiếm phần lớn gói tin nên mức giảm khoảng ~38–41%.
2. **Vì sao trên socket 100 lần tỉ lệ thu hẹp còn `78,4%`?** Khi tính cả lớp truyền tải TCP, cả REST (HTTP/1.1) và gRPC (HTTP/2) đều có header giao thức, khung HTTP/2 và 5 byte prefix của mỗi thông điệp gRPC nên tỉ lệ chênh lệch thu hẹp lại từ `62,5%` lên `78,4%`.
3. **Vì sao thời gian cùng máy gần tương đương (`34 ms` vs `42 ms`)?** Trên loopback nội bộ, độ trễ mạng gần như bằng 0 và gói tin chỉ ~100 byte; chi phí xử lý khung HTTP/2 của gRPC bù lại phần chênh lệch nhỏ của JSON. Lợi thế tốc độ của gRPC thể hiện rõ khi chạy qua mạng thật, thông điệp lớn, gọi song song nhiều luồng (multiplexing) hoặc streaming.

---

## 5. Lỗi thực tế phát hiện và cách sửa: Ca "thiếu `answerText`"

- **Hiện tượng lỗi gốc**: Khi máy khách gửi `POST /api/submissions` với JSON thiếu trường `answerText` (ví dụ `{"assignmentId":1,"studentId":"SV003"}`), trình phân tích JSON của C# gán `request.AnswerText = null`. Khi gán vào `new GradeSubmissionRequest { AnswerText = submission.AnswerText }`, lớp sinh từ Protobuf ném `ArgumentNullException` (vì kiểu `string` trong Protobuf không chấp nhận `null`), làm API trả về `500 Internal Server Error`.
- **Cách sửa trong `Submission.GrpcApi/Program.cs`**: Kiểm tra dữ liệu đầu vào ngay tại cổng REST trước khi chuyển sang Protobuf:
  - Nếu `request.AnswerText is null`, API trả về **`400 Bad Request`** với thông báo rõ ràng `{"error":"Thieu truong answerText."}` (có thể dùng `request.AnswerText ?? ""` nếu muốn cho phép nộp bài rỗng).
  - Trong `GradingService.cs` cũng dùng phòng vệ `(request.AnswerText ?? string.Empty).Trim()` để an toàn ở tầng dịch vụ nội bộ.

---

## 6. Bảng Phá thử (dự đoán trước khi chạy, chạy thật, giải thích)

| Thao tác phá thử | Dự đoán (trước khi chạy) | Kết quả thật quan sát được | Giải thích |
|---|---|---|---|
| 1. Gửi HTTP/1.1 tới dịch vụ gRPC (`Invoke-WebRequest http://localhost:5200/` và `:5101`) | Máy chủ từ chối vì chỉ bật `Protocols: Http2`, khả năng trả mã lỗi `400` | Trả về `HTTP 400 Bad Request` (`The remote server returned an error: (400) Bad Request.`) | Kestrel cấu hình `Protocols: Http2` trên cổng `http://` chỉ nhận kết nối HTTP/2, trình duyệt/HTTP/1.1 gửi vào bị từ chối ngay ở tầng giao thức |
| 2. Tắt `Grading.GrpcService` (hoặc đổi `GradingUrl` sang cổng `5999`) rồi gửi `POST /api/submissions` | `Submission.GrpcApi` không gọi được gRPC, bắt `RpcException` và trả `503` | Trả về `HTTP 503 Service Unavailable`, JSON `title: "Dich vu cham bai khong phan hoi"`, `detail: "gRPC DeadlineExceeded: "` (hoặc `Unavailable`) | API cổng ngoài không làm lộ `500`; do cơ chế chờ/thử kết nối socket của channel vượt quá hạn `deadline: 3s` nên báo `503` cùng chi tiết lỗi gRPC |
| 3. Bỏ ép `"Protocols": "Http2"` ở `Grading.GrpcService` (chạy `--Kestrel:EndpointDefaults:Protocols=Http1AndHttp2` không TLS) | Kestrel dùng HTTP/1.1 cho kết nối không TLS, client gRPC gọi sang sẽ lỗi giao thức | `Submission.GrpcApi` trả `503`, `detail: "gRPC Internal: ... HTTP/2 error code 'HTTP_1_1_REQUIRED' (0xd)"` | gRPC bắt buộc HTTP/2; khi không dùng TLS (`http://`), phải ép `"Protocols": "Http2"`, nếu không Kestrel hạ về HTTP/1.1 khiến client gRPC bị đóng kết nối |
| 4. Gửi `POST /api/submissions` với JSON thiếu `answerText` (trước và sau khi sửa) | Trước khi sửa văng `500 ArgumentNullException`; sau khi sửa trả `400 Bad Request` | Sau khi sửa trả về `HTTP 400`, body `{"error":"Thieu truong answerText."}` | Chuỗi Protobuf không nhận `null`; kiểm tra đầu vào ngay tại API biên giúp chặn lỗi sớm với mã `400` hợp lệ |
| 5. Gọi `Divide(10, 0)` và `MultiplicationTable(10)` trên `CalcGrpc` | Server ném `RpcException` với `StatusCode.InvalidArgument` và thông điệp lỗi | `Divide(10, 0) -> Loi RPC: InvalidArgument - Khong the chia cho 0.`; `MultiplicationTable(10) -> InvalidArgument - So phai tu 1 den 9.` | Dùng `RpcException` + `StatusCode` truyền nguyên vẹn mã lỗi và mô tả nghiệp vụ từ máy chủ về máy khách |
| 6. Đổi số thứ tự trường ở `.proto` phía client (`a = 2; b = 1`) so với đổi tên trường (`so_thu_nhat = 1`) | Đổi số thứ tự sẽ không báo lỗi biên dịch nhưng tính sai kết quả; đổi tên vẫn chạy đúng | Theo quy tắc tuần tự hóa Protobuf: đổi số `a=2, b=1` làm `Subtract(10, 3) = -7`; đổi tên vẫn trả `7` | Trên dây mạng Protobuf chỉ truyền **số thứ tự trường**, không truyền tên trường; do đó đổi tên được nhưng tuyệt đối không đổi số thứ tự sau khi phát hành |

---

## 7. Tổng hợp các bài tập mở rộng (BT1–BT4 & Luyện tập `CalcGrpc`)

- **Luyện tập `CalcGrpc` (`Sqrt`, `Countdown`)**:
  - `Sqrt(16) = 4`; `Sqrt(-4)` ném `InvalidArgument` (`So am khong co can bac hai.`).
  - `Countdown(5)` với `deadline = 2.5s` nhận đúng 3 phần tử (`5`, `4`, `3` tại `0s`, `1s`, `2s`) rồi dừng với `DeadlineExceeded`; phía máy chủ nhận tín hiệu hủy qua `context.CancellationToken`.
- **BT1 — `GetSubmissionHistory` (unary)**:
  - Khai báo đúng hợp đồng `/edusubmit.grading.GradingService/GetSubmissionHistory` (`HistoryRequest`, `HistoryReply`, `GradeRecord` với đủ 6 trường theo thứ tự `1..6`).
  - Lưu lịch sử trong `SubmissionStore`, kiểm tra `student_id` rỗng ném `InvalidArgument`.
- **BT2 — `WatchSubmissions` (server streaming)**:
  - Dùng `Channel<GradeRecord>` cho mỗi client đăng ký theo `student_id`. Khi có bài mới được chấm cho đúng `SV001`, server đẩy ngay vào luồng; bài của `SV002` không bị đẩy nhầm sang luồng của `SV001`.
  - **Khác biệt khi gỡ lỗi streaming so với unary**: Với unary, lỗi thường xảy ra ngay tại thời điểm `await` một lần gọi. Với server streaming, lời gọi ban đầu thành công và dữ liệu đi qua vòng `await foreach`; lỗi (mất kết nối, `DeadlineExceeded`, `Cancelled`) có thể xảy ra **giữa chừng** sau khi đã nhận một phần dữ liệu, đồng thời cần theo dõi log hai phía và giải phóng tài nguyên đăng ký (`Unsubscribe`) trong khối `finally`.
- **BT3 — So sánh 100 lần gọi REST vs gRPC**: Đã tích hợp trong `Submission.GrpcClient` (mục 4.2 ở trên).
- **BT4 — Thiết kế `notification.proto`**:
  - Lưu tại [notification.proto](GrpcSubmissionSystem/Protos/notification.proto).
  - `SendNotification` dùng **unary** vì dịch vụ gọi cần xác nhận chắc chắn hệ thống thông báo đã tiếp nhận và trả về `notification_id`.
  - `WatchNotifications` dùng **server streaming** vì phía nhận chỉ cần mở kết nối một lần để nhận liên tục nhiều thông báo phát sinh theo thời gian thực.
  - `enum NotificationKind` luôn có giá trị `NOTIFICATION_KIND_UNSPECIFIED = 0` làm mặc định theo chuẩn `proto3` để tương thích với client cũ không gửi trường này.
