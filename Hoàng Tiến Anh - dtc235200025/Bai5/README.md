# Bài 5 — gRPC với CalcGrpc và EduSubmit

Sinh viên Hoàng Tiến Anh — dtc235200025.

## Chạy với .NET 10

Từ thư mục `Hoàng Tiến Anh - dtc235200025/Bai5`, build hai solution:

```powershell
dotnet build CalcGrpc/CalcGrpc.slnx
dotnet build GrpcSubmissionSystem/GrpcSubmissionSystem.slnx
```

Mở một terminal cho mỗi dòng lệnh. Khởi động máy chủ trước khi chạy chương trình khách.

```powershell
dotnet run --project CalcGrpc/src/CalcGrpcService --no-launch-profile
dotnet run --project CalcGrpc/src/CalcGrpcClient
```

Máy chủ CalcGrpc nghe HTTP/2 tại `http://localhost:5200`. Máy khách chạy bốn phép tính, căn bậc hai, bảng cửu chương và đếm ngược. Trong lần kiểm tra, bảng 7 trả đủ 10 dòng. Bảng 9 với deadline 700 ms trả 4 dòng rồi báo `DeadlineExceeded`. `Countdown(5)` với deadline 2,5 giây trả `5, 4, 3` trước khi hết hạn. Số dòng nhận được phụ thuộc thời điểm thực thi.

```powershell
dotnet run --project GrpcSubmissionSystem/src/Grading.GrpcService
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcApi
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcClient -- http://localhost:5101 demo SV003
```

Dùng [requests.http](requests.http) để thử REST ở cổng 5000. Có thể nộp bài bằng PowerShell:

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions `
  -ContentType application/json `
  -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcClient -- http://localhost:5101 history SV001
```

Lần chạy với API mới khởi động trả `submissionId = 1001`, `score = 8` và `grader = Grading.GrpcService`. Lần nộp câu trả lời `ok` trả 3 điểm. BT1 đọc lịch sử theo đúng mã sinh viên, trả danh sách rỗng nếu chưa có bài và báo `InvalidArgument` nếu mã sinh viên rỗng. Lịch sử nằm trong bộ nhớ của dịch vụ chấm và được khởi tạo lại khi dịch vụ khởi động.

Để thử BT2, chạy lệnh sau, chờ thông báo đang theo dõi rồi nộp bài cho `SV001` và `SV002` trong khoảng 30 giây:

```powershell
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcClient -- http://localhost:5101 watch SV001
```

Luồng nhận từng bài mới của `SV001`. Khi gỡ lỗi, đặt breakpoint tại vòng `await foreach` và kiểm tra trạng thái khi đọc từng phần tử, vì lỗi có thể phát sinh sau khi luồng đã mở.

## Năm quyết định thiết kế gRPC

1. **Ranh giới.** Máy khách bên ngoài gửi JSON đến `Submission.GrpcApi` tại cổng 5000. API chuyển dữ liệu thành Protobuf và gọi `Grading.GrpcService` nội bộ qua HTTP/2 tại cổng 5101.
2. **Thủ tục.** `GradeSubmission` dùng unary vì mỗi bài nộp cần một kết quả chấm. `GetSubmissionHistory` trả một danh sách trong một phản hồi. `WatchSubmissions` mở luồng để nhận các bài vừa chấm.
3. **Thông điệp.** Yêu cầu chấm chứa mã bài nộp, mã đề, mã sinh viên và nội dung. Phản hồi chứa mã bài nộp, điểm, phản hồi và tên dịch vụ chấm. Protobuf dùng số trường để nhận diện dữ liệu, nên việc duy trì số trường giúp hai phiên bản giao tiếp tương thích.
4. **Lỗi và thời gian.** API đặt deadline 3 giây và truyền tín hiệu hủy của yêu cầu HTTP xuống gRPC. Nếu dịch vụ chấm không truy cập được hoặc hết deadline, API trả HTTP 503. Thiếu `answerText` trả HTTP 400 trước khi dựng thông điệp Protobuf.
5. **Kết nối và mã sinh.** API dùng chung một `GrpcChannel` qua DI và đọc địa chỉ từ `GradingUrl`. Từ cùng tệp `.proto`, `GrpcServices="Server"` sinh lớp cơ sở để dịch vụ override và `GrpcServices="Client"` sinh stub để API và console gọi từ xa.

## Đo kích thước thông điệp

Kết quả chế độ `demo` với câu trả lời mẫu dài 60 ký tự. Cột Protobuf gồm 5 byte khung gRPC cho mỗi thông điệp.

| Thông điệp | JSON UTF-8 | Protobuf + khung |
| --- | ---: | ---: |
| Yêu cầu | 134 B | 79 B |
| Phản hồi | 127 B | 84 B |
| Tổng | 261 B | 163 B |

Protobuf dùng thẻ trường dạng số thay cho tên thuộc tính JSON. Bảng đo kích thước thông điệp và khung gRPC, chưa tính header HTTP, TCP và thời gian truyền.

## Kiểm thử lỗi

| Thao tác | Dự đoán | Kết quả chạy | Giải thích |
| --- | --- | --- | --- |
| Gọi `Divide(10, 0)` | `InvalidArgument` | `InvalidArgument` | Dịch vụ trả lỗi nghiệp vụ trước phép chia. |
| Gọi bảng cửu chương số 10 | `InvalidArgument` | `InvalidArgument`, 0 dòng | `Number` phải thuộc khoảng 1 đến 9. |
| Gửi HTTP/1.1 đến cổng 5200 | HTTP 400 | HTTP 400 | Endpoint Kestrel yêu cầu HTTP/2. |
| Gửi JSON thiếu `answerText` | HTTP 400 | HTTP 400 | API kiểm tra trường trước khi gọi dịch vụ chấm. |
| Gửi JSON sai cú pháp | HTTP 400 | HTTP 400 | ASP.NET Core từ chối dữ liệu khi đọc JSON. |
| Dừng dịch vụ chấm rồi gửi bài | HTTP 503 | HTTP 503 | API vẫn chạy và chuyển lỗi kết nối gRPC thành HTTP 503. |

Câu C của phần luyện tập: thủ tục chưa override trả `Unimplemented`, hủy `Countdown` trả `Cancelled`, ngoại lệ thường từ dịch vụ trả `Unknown`, còn máy chủ tắt dẫn đến `Unavailable`.

## Nộp bài

Bài đặt trong thư mục cá nhân Hoàng Tiến Anh - dtc235200025/Bai5. PR gửi từ fork dtc235200025-tech/CNTTK23E về main của PTUDPTK23/CNTTK23E, với tiêu đề Bai5 - dtc235200025 - Hoàng Tiến Anh.

Hai solution đã build thành công, 0 lỗi và 0 cảnh báo. Đã chạy kiểm tra bốn phép tính, căn bậc hai, streaming, deadline, hủy yêu cầu, REST 200/400/503, gọi gRPC trực tiếp và lọc sự kiện BT2 theo sinh viên. Tệp KiemThu/KichBanTest.cs được bài giảng nhắc tới chưa có trong bộ tài liệu được cung cấp.
