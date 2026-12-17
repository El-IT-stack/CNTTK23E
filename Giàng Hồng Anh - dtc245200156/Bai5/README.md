# Bài 5: Giao tiếp giữa các dịch vụ với gRPC

Thư mục gồm hai solution .NET 10 minh họa và thực hành gRPC:
1. **`CalcGrpc/`**: Ví dụ cơ bản gồm `CalcGrpcService` (cổng `5200`) và `CalcGrpcClient` (unary, `RpcException`, `Deadline`, `CancellationToken`, server streaming `MultiplicationTable`, cùng bài luyện tập `Sqrt` và `Countdown`).
2. **`GrpcSubmissionSystem/`**: Hệ thống EduSubmit tách thành 2 dịch vụ:
   - `Grading.GrpcService` (cổng `5101`, HTTP/2 gRPC): thực hiện `GradeSubmission` (unary), `GetSubmissionHistory` (BT1 - unary), `WatchSubmissions` (BT2 - server streaming) và hợp đồng thiết kế `notification.proto` (BT4).
   - `Submission.GrpcApi` (cổng `5000`, REST/JSON): đóng vai trò API biên (gateway) nhận REST từ ngoài và gọi nội bộ vào `Grading.GrpcService` qua gRPC; đồng thời có `POST /api/grading` phục vụ so sánh REST vs gRPC (BT3).
   - `Submission.GrpcClient`: máy khách console gọi trực tiếp gRPC `:5101`, đo kích thước JSON so với Protobuf, demo `WatchSubmissions`, `GetSubmissionHistory` và benchmark 100 lần gọi REST vs gRPC (BT3).

---

## 1. Hướng dẫn build và chạy

### CalcGrpc (cổng 5200)
```powershell
cd d:\Bai5\CalcGrpc
dotnet build

# Cửa sổ 1: chạy máy chủ gRPC
dotnet run --project src/CalcGrpcService --urls http://localhost:5200

# Cửa sổ 2: chạy máy khách console
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

### GrpcSubmissionSystem (cổng 5101 và 5000)
```powershell
cd d:\Bai5\GrpcSubmissionSystem
dotnet build

# Cửa sổ 1: chạy dịch vụ chấm bài nội bộ (gRPC HTTP/2)
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101

# Cửa sổ 2: chạy API nộp bài (REST/JSON)
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000

# Cửa sổ 3: chạy máy khách gRPC console (đo JSON/Protobuf, BT1, BT2, BT3)
dotnet run --project src/Submission.GrpcClient
```

---

## 2. Năm câu hỏi thiết kế gRPC cho EduSubmit

1. **Ranh giới (Ai gọi ai? Nội bộ hay bên ngoài? Có cần chờ kết quả?)**
   - Trình duyệt, ứng dụng di động hoặc REST Client ở bên ngoài chỉ gọi vào `Submission.GrpcApi` (REST/JSON ở cổng `5000`).
   - `Submission.GrpcApi` gọi nội bộ sang `Grading.GrpcService` (gRPC ở cổng `5101`).
   - Vì sinh viên cần nhận điểm ngay sau khi nộp bài nên lời gọi từ API nộp bài sang dịch vụ chấm là **RPC đồng bộ** (`await`).

2. **Thủ tục (Tên RPC và kiểu gọi)**
   - Các thủ tục đặt tên theo động từ:
     - `GradeSubmission` (**unary**): gửi 1 bài nộp, nhận về 1 kết quả điểm.
     - `GetSubmissionHistory` (**unary**, BT1): gửi `student_id`, nhận danh sách các lần chấm trước đó (`repeated GradeRecord`).
     - `WatchSubmissions` (**server streaming**, BT2): đăng ký theo dõi một lần theo `student_id` và nhận luồng `GradeRecord` mỗi khi có bài mới của sinh viên đó được chấm.

3. **Thông điệp (Message vào/ra và số thứ tự trường)**
   - `GradeSubmissionRequest`: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `answer_text = 4`.
   - `GradeSubmissionReply`: `submission_id = 1`, `score = 2`, `feedback = 3`, `grader = 4`.
   - `HistoryRequest`: `student_id = 1`; `HistoryReply`: `student_id = 1`, `records = 2` (`repeated GradeRecord`).
   - `GradeRecord`: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `score = 4`, `feedback = 5`, `graded_at = 6`.
   - `WatchRequest`: `student_id = 1`.
   - Số thứ tự trường là định danh nhị phân trên dây nên giữ cố định sau khi phát hành hợp đồng.

4. **Lỗi và thời gian (StatusCode, Deadline, Hủy)**
   - Dữ liệu không hợp lệ (như thiếu `student_id` trong `GetSubmissionHistory`/`WatchSubmissions`, chia cho `0`, hoặc số bảng cửu chương ngoài `[1..9]`) ném `RpcException` với `StatusCode.InvalidArgument`.
   - Mọi lời gọi từ `Submission.GrpcApi` sang `Grading.GrpcService` đặt **deadline 3 giây** (`DateTime.UtcNow.AddSeconds(3)`) và truyền kèm `httpContext.RequestAborted` để hủy ngay nếu người dùng đóng kết nối.
   - Khi dịch vụ chấm bị tắt hoặc quá hạn (`RpcException`), `Submission.GrpcApi` bắt lỗi và trả về HTTP **503 Service Unavailable** rõ ràng cho máy khách, không để văng HTTP 500.

5. **Kết nối (Địa chỉ dịch vụ, vị trí `.proto`, bên Server/Client)**
   - `Submission.GrpcApi` đọc `"GradingUrl": "http://localhost:5101"` từ `appsettings.json`, tạo một `GrpcChannel` singleton và đăng ký `GradingService.GradingServiceClient` vào DI container để tiêm vào endpoint.
   - Tệp hợp đồng duy nhất đặt tại `GrpcSubmissionSystem/src/Grading.GrpcService/Protos/grading.proto`.
   - `Grading.GrpcService` đóng vai trò **Server** (`GrpcServices="Server"`); cả `Submission.GrpcApi` và `Submission.GrpcClient` đóng vai trò **Client** (`GrpcServices="Client"`).

---

## 3. Vì sao dùng `GrpcServices="Server"` và `GrpcServices="Client"`?

- Cả hệ thống chỉ giữ **một tệp `.proto` duy nhất** ở phía dịch vụ sở hữu hợp đồng (`CalcGrpcService/Protos/calculator.proto` và `Grading.GrpcService/Protos/grading.proto`). Các project gọi chỉ trỏ đường dẫn tương đối `..\...\Protos\*.proto` trong `.csproj`.
- Khi `dotnet build` chạy, `Grpc.Tools` (`protoc` + plugin C#) đọc cấu hình `<Protobuf>`:
  - `GrpcServices="Server"` sinh các lớp message và lớp cơ sở `XxxServiceBase` để máy chủ kế thừa (`override`) phần xử lý nghiệp vụ.
  - `GrpcServices="Client"` sinh các lớp message và lớp đại diện (client stub) `XxxServiceClient` để máy khách gọi RPC như gọi hàm bình thường.
  - Máy khách không thấy `XxxServiceBase`, máy chủ không sinh thừa stub client. Toàn bộ mã sinh nằm trong `obj/` nên không chỉnh sửa tay và không commit lên Git.

---

## 4. API hướng máy khách (bên ngoài) và API nội bộ (bên trong)

| Tiêu chí | API hướng máy khách (`Submission.GrpcApi :5000`) | API nội bộ (`Grading.GrpcService :5101`) |
| --- | --- | --- |
| Đối tượng gọi | Trình duyệt, mobile app, `requests.http`, PowerShell | Các microservice bên trong hệ thống |
| Công nghệ & dữ liệu | REST + JSON (văn bản, dễ đọc, dễ debug) | gRPC + HTTP/2 + Protobuf nhị phân |
| Kiểm tra kiểu | Lúc chạy (runtime) | Lúc biên dịch (compile-time) qua `.proto` |
| Lý do tách ranh giới | Trình duyệt không gọi thẳng gRPC thuần (chỉ nói HTTP/1.1 hoặc cần gRPC-Web proxy); dễ tương thích ngược và kiểm soát xác thực ở cửa trước | Tối ưu kích thước gói tin, độ trễ, hợp đồng chặt chẽ giữa các dịch vụ nội bộ |

---

## 5. Đo kích thước JSON so với Protobuf và giải thích (Bước 7 & BT3)

### Sửa lỗi giáo trình "thiếu `answerText`"
Trong code mẫu giáo trình, khi body JSON thiếu trường `answerText`, `SubmitAssignmentRequest.AnswerText` có giá trị `null`. Chuỗi trong Protobuf không chấp nhận `null` nên `new GradeSubmissionRequest { AnswerText = submission.AnswerText }` sẽ ném `ArgumentNullException` (gây lỗi HTTP 500).  
Trong `Submission.GrpcApi/Program.cs`, lỗi này đã được sửa bằng:
- Chuẩn hóa `var answerText = request.AnswerText ?? "";` (trả `200 OK` với `score = 3` thay vì 500).
- Kiểm tra `studentId` rỗng/thiếu để trả `400 Bad Request`.

### So sánh kích thước và hiệu năng (tham chiếu số đo mẫu từ bài thực hành)
*(Chạy `dotnet run --project src/Submission.GrpcClient` khi cả `Grading.GrpcService` và `Submission.GrpcApi` đang bật để xem số đo thực tế trực tiếp trên máy bạn.)*

| Phép đo (cùng bài nộp 60 ký tự `answerText`) | REST / JSON | gRPC / Protobuf | Ghi chú / Giải thích |
| --- | --- | --- | --- |
| Nội dung 1 yêu cầu (`GradeSubmissionRequest`) | 134 B | 79 B (74 B payload + 5 B frame, ~59%) | Protobuf chỉ gửi số thứ tự trường + dữ liệu nhị phân, bỏ toàn bộ tên trường JSON |
| Nội dung 1 phản hồi (`GradeSubmissionReply`) | 127 B | 84 B (~66%) | Giảm chi phí lặp tên key `"submissionId"`, `"score"`, `"feedback"`, `"grader"` |
| 100 lần gọi qua socket (`studentId = "BENCH"`) | ~53 584 B | ~43 500 B (~81%) | Header HTTP/2 (dù đã nén HPACK) và 5 byte khung gRPC làm khoảng cách tổng byte trên dây thu hẹp lại so với đo payload thuần |
| Thời gian 100 lần gọi trên cùng máy (loopback) | ~24–78 ms | ~62–68 ms | Với gói tin nhỏ trên loopback, gRPC **không tự động nhanh hơn** REST; lợi thế tốc độ chỉ rõ rệt khi qua mạng thật, thông điệp lớn, gọi song song (multiplexing) hoặc streaming |

### Ghi chú BT2 & BT4
- **BT2 (`WatchSubmissions` - gỡ lỗi streaming so với unary)**: Với unary, lỗi hoặc kết quả đến một lần khi `await` trả về. Với server streaming, dữ liệu về theo từng phần tử trong vòng `await foreach (var r in call.ResponseStream.ReadAllAsync(...))`; lỗi (`DeadlineExceeded`, `Cancelled`, rớt kết nối) có thể xảy ra **giữa chừng** sau khi đã nhận một số phần tử nên cần theo dõi log cả hai phía (server `Channel` + client `ReadAllAsync`) và xử lý dọn dẹp subscriber trong `finally`.
- **BT4 (`notification.proto`)**:
  - `SendNotification` chọn **unary** vì bên gửi cần nhận ngay `notification_id` và trạng thái `accepted` xác nhận đã tiếp nhận.
  - `WatchNotifications` chọn **server streaming** vì máy khách chỉ mở 1 kết nối để nhận liên tục nhiều thông báo mới do máy chủ đẩy xuống.
  - `enum NotificationKind` luôn đặt giá trị `0` là `NOTIFICATION_KIND_UNSPECIFIED` theo chuẩn proto3 (nếu client cũ không gán trường này, server đọc mặc định là `0`).

---

## 6. Bảng Phá thử (dự đoán trước, chạy sau)

| Thao tác phá thử | Dự đoán (trước khi chạy) | Kết quả thật | Giải thích |
| --- | --- | --- | --- |
| 1. Tắt `Grading.GrpcService` (`:5101`) rồi gửi `POST http://localhost:5000/api/submissions` | API biên không kết nối được dịch vụ chấm và trả lỗi 503 | HTTP `503 Service Unavailable`: `"gRPC Unavailable: Error connecting to subchannel."` | `Submission.GrpcApi` bắt `RpcException` (`StatusCode.Unavailable`) và chuyển thành HTTP 503 rõ ràng |
| 2. Mở trực tiếp `http://localhost:5101` (hoặc `:5200`) bằng trình duyệt web | Trình duyệt báo lỗi vì chỉ nói HTTP/1.1 còn gRPC bắt buộc HTTP/2 | HTTP `400`: `"HTTP/1.x request ... HTTP/2 only endpoint"` | Kestrel cấu hình `Protocols: "Http2"` cho endpoint gRPC nên từ chối kết nối HTTP/1.1 từ trình duyệt |
| 3. Xóa khối `"Kestrel": { "EndpointDefaults": { "Protocols": "Http2" } }` trong `appsettings.json` khi chạy `http://` | Client gRPC không thương lượng được HTTP/2 do không có TLS | `RpcException` / API trả `503` (`gRPC Internal`: `HTTP_1_1_REQUIRED`) | Chạy `http://` (không TLS) trên Kestrel mặc định chỉ bật HTTP/1.1; phải khai báo ép `Http2` |
| 4. Đổi số thứ tự trường trong `calculator.proto` phía client (`a = 2; b = 1`) so với server (`a = 1; b = 2`) | Kết quả phép tính không đối xứng (`Subtract`, `Divide`) bị đảo ngược ngầm | `Subtract(10, 3) = -7`, `Divide(100, 4) = 0.04`, không báo lỗi biên dịch | Protobuf chỉ truyền số thứ tự trường trên dây, không truyền tên trường nên server đọc ngược `a` và `b` |
| 5. Gửi `POST /api/submissions` với JSON thiếu `answerText` (trước vs sau khi sửa) | Trước khi sửa: văng `ArgumentNullException` (500). Sau khi sửa `?? ""`: chấm điểm bình thường | Trước sửa: `500 ArgumentNullException`; sau sửa: `200 OK` (`score = 3`) | Chuỗi Protobuf không nhận `null`; gán mặc định `""` giúp xử lý an toàn câu trả lời trống |
| 6. Đổi tên `rpc Add` thành `rpc Cong` trong `.proto` mà quên sửa `CalculatorService.cs` | Biên dịch thất bại do lệch chữ ký hàm kế thừa từ `CalculatorBase` | Lỗi build `CS0115: no suitable method found to override` | Hợp đồng `.proto` sinh lớp cơ sở mới khiến trình biên dịch phát hiện lệch tên thủ tục ngay lúc build |
