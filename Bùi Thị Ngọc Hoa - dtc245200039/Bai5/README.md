# Bài 5: Lời gọi thủ tục từ xa với gRPC và Protocol Buffers

Môn học: **Phát triển ứng dụng phân tán**  
Sinh viên: **Bùi Thị Ngọc Hoa** — MSSV: **dtc245200039**

---

## Cấu trúc thư mục

- [`CalcGrpc/`](./CalcGrpc/): Dịch vụ máy tính gRPC (`CalcGrpcService` + `CalcGrpcClient`) minh họa hợp đồng `.proto`, Unary RPC, 3 cơ chế chống treo (`InvalidArgument`, `DeadlineExceeded`, `Cancelled`) và Server Streaming (`MultiplicationTable`).
- [`GrpcSubmissionSystem/`](./GrpcSubmissionSystem/): Hệ thống nộp bài và chấm bài nội bộ qua gRPC (`Grading.GrpcService`, `Submission.GrpcApi`, `Submission.GrpcClient`), bài tập mở rộng **BT1** (`GetSubmissionHistory`) và đo so sánh kích thước gói tin **JSON vs Protobuf**.
- [`anh/`](./anh/): Ảnh chụp kết quả biên dịch và chạy thực tế từng phần của cả hai solution.

---

## Phần 1: `CalcGrpc` — Unary RPC, Xử lý lỗi/Deadline và Server Streaming

### 1.1. Biên dịch solution và kiểm tra sinh mã tự động từ `calculator.proto`
![01-calc-build-proto](anh/01-calc-build-proto.png)

- **Thấy:** Lệnh `dotnet build` báo `Build succeeded` với `0 Warning(s), 0 Error(s)`. Trong thư mục `obj/Debug/net10.0` tự động xuất hiện tệp `CalculatorGrpc.cs` ở cả phía Server (`GrpcServices="Server"`) và phía Client (`GrpcServices="Client"`).
- **Giải thích:** Công cụ `Grpc.Tools` đọc hợp đồng `calculator.proto` trong quá trình build để sinh lớp cơ sở `Calculator.CalculatorBase` cho máy chủ kế thừa và lớp stub `Calculator.CalculatorClient` cho máy khách gọi từ xa như hàm nội bộ.

### 1.2. Gọi Unary RPC cơ bản và 3 cơ chế chống treo (`StatusCode`, `Deadline`, `Cancellation`)
![02-calc-unary-va-loi](anh/02-calc-unary-va-loi.png)

- **Thấy:**
  - Các phép tính Unary chạy đúng: `Add(10, 20) = 30`, `Multiply(7, 8) = 56`, `Divide(100, 4) = 25`.
  - Khi gọi `Divide(10, 0)`, máy chủ ném lỗi và máy khách bắt được `Loi RPC: InvalidArgument - Khong the chia cho 0.`.
  - Gọi kèm `deadline` đã qua nhận `Loi RPC: DeadlineExceeded`; gọi kèm `CancellationToken` đã hủy nhận `Loi RPC: Cancelled`.
- **Giải thích:** Trong môi trường phân tán, gRPC chuẩn hóa mã trạng thái qua `RpcException` (`StatusCode`) đồng thời hỗ trợ truyền `deadline` và `CancellationToken` trên từng lời gọi để tránh máy khách chờ vô hạn khi dịch vụ đích chậm hoặc gặp sự cố.

### 1.3. Server Streaming (`MultiplicationTable`) trọn vẹn và cắt giữa chừng bằng Deadline `700ms`
![03-calc-server-streaming](anh/03-calc-server-streaming.png)

- **Thấy:**
  - Với bảng cửu chương `7` (`DelayMs = 200`, không đặt deadline), máy chủ gửi lần lượt 10 dòng và máy khách nhận trọn vẹn từ dòng 1 đến dòng 10 qua `ReadAllAsync()`.
  - Với bảng cửu chương `9` (`DelayMs = 200`, `deadline: 700ms`), máy khách nhận được 4 dòng rồi dừng với `Loi RPC: DeadlineExceeded sau 4 dong`; đồng thời phía máy chủ cũng ghi nhận `Service method 'MultiplicationTable' canceled` và dừng vòng lặp ngay lập tức.
- **Giải thích:** Nhờ truyền `context.CancellationToken` vào `Task.Delay(request.DelayMs, context.CancellationToken)` trên máy chủ, tín hiệu hết hạn `deadline` từ máy khách được lan truyền qua khung HTTP/2 `RST_STREAM`, giúp máy chủ giải phóng tài nguyên ngay mà không chạy thừa các bước còn lại.

---

## Phần 2: `GrpcSubmissionSystem` — REST Gateway gọi gRPC nội bộ & So sánh JSON vs Protobuf

### 2.1. Biên dịch 3 project và sinh mã từ hợp đồng `grading.proto`
![04-edu-build-proto](anh/04-edu-build-proto.png)

- **Thấy:** Cả 3 project (`Grading.GrpcService`, `Submission.GrpcApi`, `Submission.GrpcClient`) đều biên dịch thành công (`0 Error(s)`) và sinh tệp `GradingGrpc.cs` từ cùng một tệp hợp đồng `grading.proto`.
- **Giải thích:** `Grading.GrpcService` biên dịch với `GrpcServices="Server"`, trong khi `Submission.GrpcApi` và `Submission.GrpcClient` tham chiếu trực tiếp tới `..\Grading.GrpcService\Protos\grading.proto` với `GrpcServices="Client"`, đảm bảo hợp đồng kiểu chặt đồng nhất giữa các dịch vụ.

### 2.2. Luồng REST -> gRPC (`POST /api/submissions`) và Bài tập mở rộng BT1 (`GET /api/submissions/{studentId}/history`)
![05-edu-rest-grpc-va-bt1-history](anh/05-edu-rest-grpc-va-bt1-history.png)

- **Thấy:**
  - Terminal 1 chạy `Grading.GrpcService` (HTTP/2 cổng `5101`), Terminal 2 chạy `Submission.GrpcApi` (REST cổng `5100`).
  - Terminal 3 gửi yêu cầu `POST /api/submissions` bằng JSON tới cổng `5100` -> `Submission.GrpcApi` chuyển tiếp qua gRPC sang cổng `5101`, Terminal 1 in `[Grading] cham bai 1001 cua SV001: 10 diem` và trả kết quả JSON `HTTP 200 OK` về cho máy khách.
  - Gọi tiếp `GET /api/submissions/SV001/history` (BT1) trả về đầy đủ danh sách `records` lịch sử các lần chấm điểm của `SV001`.
- **Giải thích:** Mô hình kết hợp **REST ở biên ngoài** (thân thiện với trình duyệt, ứng dụng web/mobile) và **gRPC ở nội bộ** (hiệu năng cao trên HTTP/2 + Protobuf). `GrpcChannel` và `GradingServiceClient` được đăng ký `Singleton` trong DI giúp tái sử dụng kết nối TCP/HTTP2 hiệu quả.

### 2.3. Gọi gRPC trực tiếp và đo kích thước gói tin JSON vs Protobuf (`Submission.GrpcClient`)
![06-edu-grpc-client-protobuf-vs-json](anh/06-edu-grpc-client-protobuf-vs-json.png)

- **Thấy:**
  - Yêu cầu (`Request`): JSON tốn **`134` byte**, Protobuf (đã cộng 5 byte khung gRPC) chỉ tốn **`79` byte**.
  - Phản hồi (`Reply`): JSON tốn **`127` byte**, Protobuf tốn **`84` byte**.
  - Tổng cộng cả lượt đi–về: JSON **`261` byte** so với Protobuf **`163` byte** (tiết kiệm ~37,5% dung lượng), kèm chuỗi nhị phân mã hóa dạng hex `08E90710011A055356303031223C6752...`.
- **Giải thích:** JSON lặp lại toàn bộ tên trường dạng chuỗi văn bản (`"submissionId"`, `"assignmentId"`, `"studentId"`, `"answerText"`), còn Protobuf thay tên trường bằng thẻ số (`1, 2, 3, 4`) chỉ tốn 1 byte và nén số nguyên bằng `Varint` (`1001` mã hóa thành `E9 07`).

### 2.4. Thí nghiệm chịu lỗi: Tắt `Grading.GrpcService` khi `Submission.GrpcApi` vẫn đang chạy
![07-edu-loi-503-khi-tat-grading](anh/07-edu-loi-503-khi-tat-grading.png)

- **Thấy:** Khi dừng `Grading.GrpcService` (`Ctrl+C`) rồi gửi `POST /api/submissions`, `Submission.GrpcApi` không bị sập mà bắt ngoại lệ `RpcException` và trả về `HTTP/1.1 503 Service Unavailable` (`"title": "Dich vu cham bai khong phan hoi"`).
- **Giải thích:** Nhờ đặt `deadline: DateTime.UtcNow.AddSeconds(3)` và khối `try / catch (RpcException ex)` chuyển đổi lỗi gRPC sang `Results.Problem(..., statusCode: 503)`, cổng API cô lập được sự cố của dịch vụ phía sau và phản hồi rõ ràng cho phía gọi.
