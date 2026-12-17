# Bài 5: Giao tiếp giữa các dịch vụ với gRPC

## 1. Mục tiêu

- Hiểu mô hình gọi thủ tục từ xa (RPC), vai trò của hợp đồng `.proto` và cơ chế sinh mã *client stub* / *server stub* qua `Grpc.Tools`.
- Nắm vững 3 trụ cột của gRPC: **HTTP/2** (ghép luồng trên một kết nối, nén header HPACK), **Protocol Buffers** (định dạng nhị phân theo số thứ tự trường), và các kiểu gọi **Unary** / **Server Streaming**.
- Phân biệt rõ ranh giới **API hướng máy khách (REST/JSON ở cổng ngoài)** và **API nội bộ (gRPC/Protobuf bên trong)** thông qua hệ thống **EduSubmit gRPC** (`Submission.GrpcApi` gọi `Grading.GrpcService`).
- Xử lý lỗi gRPC (`RpcException`, `StatusCode`, `deadline`, `CancellationToken`) và ánh xạ sang mã HTTP phù hợp (`400`, `503`) ở tầng cổng API.

---

## 2. Cấu trúc thư mục

```text
Bai5/
├─ CalcGrpc/                                 # Phần 2: Ví dụ CalcGrpc (Unary & Server Streaming)
│  ├─ CalcGrpc.slnx
│  └─ src/
│     ├─ CalcGrpcService/                    # Máy chủ gRPC (cổng 5200, HTTP/2)
│     │  ├─ Protos/calculator.proto
│     │  ├─ Services/CalculatorService.cs
│     │  ├─ appsettings.json
│     │  └─ Program.cs
│     └─ CalcGrpcClient/                     # Máy khách Console gRPC
│        └─ Program.cs
├─ GrpcSubmissionSystem/                     # Phần 3: EduSubmit gRPC + BT1
│  ├─ GrpcSubmissionSystem.slnx
│  ├─ requests.http                          # >= 6 ca kiểm thử REST ở cổng 5000
│  └─ src/
│     ├─ Grading.GrpcService/                # Dịch vụ chấm bài gRPC nội bộ (cổng 5101, HTTP/2)
│     │  ├─ Protos/grading.proto
│     │  ├─ Services/GradingService.cs
│     │  ├─ appsettings.json
│     │  └─ Program.cs
│     ├─ Submission.GrpcApi/                 # Cổng REST bên ngoài (cổng 5000) -> gọi gRPC 5101
│     │  ├─ appsettings.json
│     │  └─ Program.cs
│     └─ Submission.GrpcClient/              # Console đo JSON vs Protobuf & kiểm thử BT1
│        └─ Program.cs
├─ images/                                   # Ảnh chụp minh chứng kết quả chạy
└─ README.md
```

---

## 3. Công nghệ sử dụng

- **Ngôn ngữ & nền tảng:** C#, .NET 10 (`net10.0`).
- **Máy chủ gRPC:** ASP.NET Core với gói `Grpc.AspNetCore` (`2.85.0`), cấu hình Kestrel `"Protocols": "Http2"`.
- **Máy khách gRPC (Console & Web API):** `Grpc.Net.Client` (`2.85.0`), `Google.Protobuf` (`3.36.2`), `Grpc.Tools` (`2.86.0`).
- **Kiểm thử REST:** `GrpcSubmissionSystem/requests.http` và PowerShell `Invoke-RestMethod`.

---

## 4. Hướng dẫn chạy Phần 2 (`CalcGrpc`)

Mở thư mục `Bai5/CalcGrpc`, chạy Server và Client trên **2 terminal riêng biệt**:

**Terminal 1 – Chạy máy chủ `CalcGrpcService` (cổng `5200`):**

```powershell
cd CalcGrpc
dotnet build
dotnet run --project src/CalcGrpcService --urls http://localhost:5200
```

**Terminal 2 – Chạy máy khách `CalcGrpcClient`:**

```powershell
cd CalcGrpc
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

![Kết quả chạy CalcGrpc](./images/image.png)

---

## 5. Hướng dẫn chạy Phần 3 (`GrpcSubmissionSystem` – EduSubmit gRPC)

Mở thư mục `Bai5/GrpcSubmissionSystem`, chạy trên **3 cửa sổ Terminal riêng biệt**:

**Terminal 1 – Chạy dịch vụ chấm bài nội bộ `Grading.GrpcService` (cổng `5101`, HTTP/2):**

```powershell
cd GrpcSubmissionSystem
dotnet build
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101
```

**Terminal 2 – Chạy API nộp bài `Submission.GrpcApi` (cổng `5000`, REST/JSON):**

```powershell
cd GrpcSubmissionSystem
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000
```

**Terminal 3 – Gửi bài qua REST hoặc chạy `Submission.GrpcClient`:**

```powershell
# Kiểm tra cổng REST
Invoke-RestMethod -Method Get -Uri http://localhost:5000/

# Nộp bài qua REST (cổng 5000 -> gRPC 5101)
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'

# Chạy máy khách gRPC trực tiếp (đo JSON vs Protobuf + test BT1 GetSubmissionHistory)
cd GrpcSubmissionSystem
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101
```

![Khởi chạy Grading.GrpcService (5101) và Submission.GrpcApi (5000)](./images/image%20copy.png)

![Kết quả chạy Submission.GrpcClient đo JSON/Protobuf và BT1 GetSubmissionHistory](./images/image%20copy%202.png)

---

## 6. Giải thích thiết kế – 5 câu hỏi thiết kế gRPC (EduSubmit)

1. **Ranh giới:**
   - `Submission.GrpcApi` đứng ở biên ngoài (cổng `5000`), tiếp nhận JSON từ trình duyệt/PowerShell/REST Client rồi gọi nội bộ sang `Grading.GrpcService` (cổng `5101`) bằng gRPC. Máy khách bên ngoài chỉ thấy REST và không gọi trực tiếp vào dịch vụ chấm. Vì API cần điểm ngay để trả cho sinh viên nên dùng RPC đồng bộ (`await ...Async`).
2. **Thủ tục:**
   - `rpc GradeSubmission (GradeSubmissionRequest) returns (GradeSubmissionReply);` — kiểu **Unary** (1 yêu cầu -> 1 phản hồi).
   - **BT1 mở rộng:** `rpc GetSubmissionHistory (HistoryRequest) returns (HistoryReply);` — kiểu **Unary** trả về danh sách lịch sử các lần chấm của một sinh viên.
3. **Thông điệp:**
   - `GradeSubmissionRequest`: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `answer_text = 4`.
   - `GradeSubmissionReply`: `submission_id = 1`, `score = 2`, `feedback = 3`, `grader = 4`.
   - `HistoryRequest`: `student_id = 1`; `HistoryReply`: `student_id = 1`, `repeated GradeRecord records = 2` (với `GradeRecord` gồm `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `score = 4`, `feedback = 5`, `graded_at = 6`).
4. **Lỗi và thời gian:**
   - Đặt hạn chót `deadline: DateTime.UtcNow.AddSeconds(3)` và truyền `httpContext.RequestAborted` xuống lời gọi gRPC để hủy kịp thời khi máy khách ngắt kết nối.
   - Khi dịch vụ chấm tắt (`Unavailable`) hoặc quá hạn (`DeadlineExceeded`), `Submission.GrpcApi` bắt `RpcException` và trả về **HTTP `503 Service Unavailable`** thay vì để văng lỗi `500`. Khi dữ liệu không hợp lệ (`InvalidArgument` hoặc thiếu trường JSON như `answerText`), trả về **HTTP `400 Bad Request`**.
5. **Kết nối & sinh mã (`GrpcServices="Server"` vs `GrpcServices="Client"`):**
   - Hợp đồng `grading.proto` chỉ đặt một bản duy nhất tại `src/Grading.GrpcService/Protos/grading.proto`.
   - `Grading.GrpcService` khai báo `GrpcServices="Server"` để `Grpc.Tools` sinh lớp cơ sở `GradingService.GradingServiceBase` dùng để **kế thừa** cài đặt nghiệp vụ.
   - `Submission.GrpcApi` (dù là Web API nhưng đóng vai trò **máy khách gRPC**) và `Submission.GrpcClient` cùng khai báo `GrpcServices="Client"` trỏ tới `..\Grading.GrpcService\Protos\grading.proto` để sinh lớp `GradingService.GradingServiceClient` dùng để **gọi** thủ tục, kết nối tới `http://localhost:5101` (đọc từ `GradingUrl` trong `appsettings.json` và dùng chung một `GrpcChannel` dạng Singleton).

---

## 7. API ngoài/trong và so sánh kích thước JSON vs Protobuf

- **Vì sao dùng cả REST và gRPC:**
  - **REST (JSON, HTTP/1.1 hoặc HTTP/2) ở cửa trước:** dễ đọc, trình duyệt và công cụ REST gọi được trực tiếp, dễ gỡ lỗi bằng `requests.http`.
  - **gRPC (Protobuf nhị phân, HTTP/2) ở cửa sau:** có hợp đồng `.proto` chặt chẽ kiểm tra kiểu lúc biên dịch, kích thước gói tin nhỏ vì **không gửi tên trường trên dây mà chỉ gửi số thứ tự trường**.
- **Số đo JSON so với Protobuf (từ `Submission.GrpcClient`):**

| Thành phần | REST / JSON | gRPC / Protobuf (+ 5 byte khung) | Ghi chú |
|---|---:|---:|---|
| 1 yêu cầu (`GradeSubmissionRequest`) | **134 B** | **79 B** (59%) | Protobuf bỏ toàn bộ tên trường (`submissionId`, `assignmentId`, `studentId`, `answerText`), chỉ gửi số thứ tự `1..4`. |
| 1 phản hồi (`GradeSubmissionReply`) | **127 B** | **84 B** (66,1%) | Bỏ tên trường (`submissionId`, `score`, `feedback`, `grader`). |
| **Tổng (yêu cầu + phản hồi)** | **261 B** | **163 B** (62,5%) | Đo thực tế từ `Submission.GrpcClient`; `Protobuf (hex)`: `08E90710011A055356303031223C67...`. |

- **Khắc phục lỗi thiếu `answerText` trong giáo trình:**
  - Trong code giáo trình, nếu gán thẳng `request.AnswerText` (bị `null` khi JSON thiếu `answerText`) vào `GradeSubmissionRequest.AnswerText`, Protobuf sẽ ném `ArgumentNullException` (HTTP `500`). Đã sửa trong `Submission.GrpcApi/Program.cs` bằng `request.AnswerText ?? ""` (và `request.StudentId ?? ""`) theo gợi ý slide 59 để không bị lỗi `500`.

---

## 8. Bảng phá thử thực tế

### 8.1. Phần 2 – `CalcGrpc` (cổng `5200`)

| Thao tác | Dự đoán | Kết quả thực tế | Giải thích |
|---|---|---|---|
| Gọi `Divide(10, 0)` | Server ném `InvalidArgument` vì chia cho 0. | *(Điền kết quả thật: `Loi RPC: InvalidArgument - Khong the chia cho 0.`)* | `CalculatorService.Divide` kiểm tra `request.B == 0` và ném `RpcException(StatusCode.InvalidArgument)`. |
| Gọi `MultiplicationTable` với `Number = 10` | Server ném `InvalidArgument` vì ngoài khoảng `1..9`. | *(Điền kết quả thật)* | `CalculatorService.MultiplicationTable` kiểm tra `request.Number < 1 || request.Number > 9`. |
| Đặt `deadline` quá khứ (`AddMilliseconds(-1)`) | Client hủy ngay và báo `DeadlineExceeded`. | *(Điền kết quả thật: `Loi RPC: DeadlineExceeded`)* | Hạn chót hết hiệu lực nên gRPC tự động cắt lời gọi. |
| Hủy bằng `CancellationToken` (`cts.Cancel()`) | Lời gọi bị hủy phía client, báo `Cancelled`. | *(Điền kết quả thật: `Loi RPC: Cancelled`)* | Token ở trạng thái đã hủy nên lời gọi kết thúc với `StatusCode.Cancelled`. |
| Streaming bảng `9` (`DelayMs = 200`, `deadline = 700 ms`) | Nhận 4 dòng đầu rồi cắt luồng với `DeadlineExceeded`. | Nhận đủ 4 dòng (`9 x 1 = 9` đến `9 x 4 = 36`) rồi in `-> Loi RPC: DeadlineExceeded sau 4 dong`. | Dòng 1..4 gửi ở ~0, 200, 400, 600 ms; tới 700 ms hết hạn nên gRPC cắt luồng và hủy `context.CancellationToken` phía Server. |

### 8.2. Phần 3 – `EduSubmit gRPC` (`5000` -> `5101`)

| Thao tác | Dự đoán | Kết quả thực tế | Giải thích |
|---|---|---|---|
| Tắt `Grading.GrpcService` (`5101`) rồi gọi `POST /api/submissions` | API biên trả về HTTP `503` báo dịch vụ chấm không phản hồi. | *(Điền kết quả thật: HTTP `503`, `gRPC Unavailable: Error connecting to subchannel.`)* | `Submission.GrpcApi` bắt `RpcException` và ánh xạ sang HTTP `503` thay vì `500`. |
| Gửi JSON thiếu trường `answerText` | Trước khi sửa: lỗi `500 ArgumentNullException`; sau khi sửa bằng `request.AnswerText ?? ""`: trả `200 OK` với `score = 3`. | *(Điền kết quả thật)* | Chuỗi Protobuf không nhận giá trị `null`; dùng `?? ""` giúp tránh crash `500` và chấm theo độ dài rỗng (`3` điểm). |
| Mở `http://localhost:5101` bằng trình duyệt | Trình duyệt nhận lỗi HTTP `400` vì không nói HTTP/2 không TLS. | *(Điền kết quả thật)* | `Grading.GrpcService` chỉ lắng nghe HTTP/2 (`Protocols = Http2`), còn trình duyệt gọi `http://` bằng HTTP/1.1. |
| Bỏ khối `"Kestrel"` (`"Protocols": "Http2"`) ở `Grading.GrpcService` | API gọi sang dịch vụ chấm bị lỗi giao thức `HTTP_1_1_REQUIRED` (`503`). | *(Điền kết quả thật)* | Không dùng TLS (`http://`) mà không ép `Http2` thì Kestrel từ chối HTTP/2 -> gRPC `Internal` (`HTTP_1_1_REQUIRED`), API biên trả `503`. |
| Gọi `GetSubmissionHistory("")` với `student_id` rỗng | Dịch vụ chấm trả `InvalidArgument`. | `BT1 - GetSubmissionHistory(SV001): bai 1001: 8 diem . bai 1001: 8 diem . bai 1003: 10 diem . student_id rong -> InvalidArgument`. | `GradingService.GetSubmissionHistory` kiểm tra `string.IsNullOrWhiteSpace(request.StudentId)`. |
