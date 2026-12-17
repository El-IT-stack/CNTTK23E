# Bài 5 · Giao tiếp giữa các dịch vụ với gRPC

Thực hành theo Phần 2 và Phần 3 của bài giảng của TS. Dương Thu Mây, dùng .NET SDK 10.

## Phần 2 · CalcGrpc

`calculator.proto` đặt trong `CalcGrpcService/Protos`. Dự án máy chủ dùng `GrpcServices="Server"` để sinh `CalculatorBase` cho lớp `CalculatorService` kế thừa. Dự án console dùng `GrpcServices="Client"` với cùng tệp để sinh `CalculatorClient`. Sau khi build, mã sinh nằm trong `obj/Debug/net10.0` của từng project.

Từ thư mục `Bai5/CalcGrpc`, build rồi chạy hai lệnh `dotnet run` ở hai terminal riêng.

```powershell
dotnet build CalcGrpc.slnx
dotnet run --project src/CalcGrpcService --urls http://localhost:5200
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

- Bước 1–3 tạo solution, khai báo bốn phép tính unary và bảng cửu chương server streaming trong `.proto`, rồi cấu hình sinh mã cho hai phía.
- Bước 4–6 cài phép tính trong `CalculatorService`, bật HTTP/2 qua Kestrel, rồi tạo `GrpcChannel` và gọi stub ở console.
- Bước 7–8 kiểm tra chia cho 0, deadline, hủy yêu cầu và đọc từng dòng với `ReadAllAsync`.
- Luyện tập A và B dùng `Sqrt` và `Countdown`. Với deadline 2,5 giây, `Countdown(5)` thường nhận 5, 4, 3 rồi hết hạn.
- Đáp án C theo thứ tự là `Unimplemented`, `Cancelled`, `Unknown` và `Unavailable`.

Kết quả chạy ghi nhận `Add(10, 20) = 30`, `Subtract(10, 3) = 7`, `Multiply(7, 8) = 56` và `Divide(100, 4) = 25`. Máy khách nhận đủ 10 dòng của bảng 7. Luồng bảng 9 nhận 4 dòng rồi trả `DeadlineExceeded`. `Sqrt(16)` trả 4 và `Countdown(5)` nhận 5, 4, 3 trước khi hết hạn.

## Phần 3 · EduSubmit

```text
Máy khách -> REST/JSON :5000 -> Submission.GrpcApi
                               -> gRPC/Protobuf :5101 -> Grading.GrpcService
```

1. **Ranh giới.** Máy khách gửi bài qua REST. API biên chờ dịch vụ nội bộ chấm xong để trả điểm trong cùng phản hồi.
2. **Thủ tục.** `GradeSubmission` và BT1 `GetSubmissionHistory` là unary. Mỗi lời gọi trả một thông điệp. Thông điệp lịch sử chứa danh sách `repeated GradeRecord`.
3. **Thông điệp.** Yêu cầu chấm gồm `submission_id` (1), `assignment_id` (2), `student_id` (3) và `answer_text` (4). Phản hồi gồm `submission_id` (1), `score` (2), `feedback` (3) và `grader` (4). Protobuf dùng số trường để nhận diện dữ liệu trên dây.
4. **Lỗi và thời gian.** API đặt deadline 3 giây, truyền token hủy của HTTP và trả 503 khi RPC lỗi trong lúc máy khách còn chờ. BT1 trả `InvalidArgument` nếu thiếu mã sinh viên.
5. **Kết nối.** `GradingUrl` mặc định là `http://localhost:5101`. API tái sử dụng một kênh và một stub qua DI. `Grading.GrpcService` giữ `grading.proto` với chế độ `Server`. API và console cùng tham chiếu tệp với chế độ `Client`.

Từ thư mục `Bai5/GrpcSubmissionSystem`, build solution rồi mở hai terminal cho dịch vụ chấm và API, mỗi terminal chạy một lệnh.

```powershell
dotnet build GrpcSubmissionSystem.slnx
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000
```

Ở terminal thứ ba, gửi bài mẫu rồi chạy console gọi gRPC trực tiếp và đọc lịch sử.

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101
```

- Bước 1–3 tạo ba project, sinh mã từ hợp đồng và chấm theo độ dài sau `Trim()`. Các ngưỡng 12, 40 và 80 ký tự tương ứng 6, 8 và 10 điểm. Dưới 12 ký tự nhận 3 điểm.
- Bước 4–6 đăng ký client qua DI, chuyển REST JSON sang yêu cầu Protobuf, rồi trả điểm về JSON. Dùng [requests.http](GrpcSubmissionSystem/requests.http) để chạy các ca REST.
- Bước 7 gọi gRPC trực tiếp, đo kích thước và in các byte Protobuf ở dạng hex.
- Bước 8 kiểm tra 503 khi tắt dịch vụ chấm. JSON thiếu hoặc có `answerText: null` được đổi thành chuỗi rỗng, vì trường chuỗi của Protobuf từ chối `null`. Một bài như vậy được 3 điểm.
- BT1 dùng mã bài tăng dần từ 1001 tại REST API. Lịch sử theo sinh viên được lưu trong bộ nhớ dịch vụ chấm và mất khi khởi động lại. Console gửi trực tiếp mã 1001 như ví dụ đo của slide 58, nên lịch sử có thể thấy mã này lặp lại khi chạy cả hai ví dụ liên tiếp.

Kết quả chạy bài mẫu là HTTP 200 với `submissionId = 1001`, `score = 8` và `grader = "Grading.GrpcService"`. Log của dịch vụ chấm có dòng `[Grading] cham bai 1001 cua SV001: 8 diem`. Console đọc được lịch sử của SV001 gồm bài 8 điểm và bài 10 điểm. Các bài của SV002 và SV003 thuộc lịch sử riêng.

### So sánh kích thước

| Thông điệp mẫu | JSON UTF-8 | Protobuf + 5 byte khung gRPC |
| --- | ---: | ---: |
| Yêu cầu chấm | 134 B | 79 B |
| Phản hồi chấm | 127 B | 84 B |
| Tổng | 261 B | 163 B |

Console tuần tự hóa cùng các trường ở hai định dạng, gồm cả `submissionId` trong yêu cầu chấm nội bộ. Yêu cầu gRPC nhỏ hơn khoảng 41% ở mẫu này vì Protobuf gửi số trường và bỏ tên trường. Phép đo chỉ tính nội dung và khung gRPC. Header, kết nối và độ trễ cần phép đo riêng.

### Phá thử

| Thao tác | Dự đoán trước khi chạy | Kết quả quan sát | Giải thích |
| --- | --- | --- | --- |
| Gọi cổng 5200 bằng HTTP/1.1 | HTTP 400 | HTTP 400 | Kestrel chỉ chấp nhận HTTP/2 ở cổng này. |
| Gửi yêu cầu bảng cửu chương số 10 | `InvalidArgument` | `InvalidArgument` | Dịch vụ giới hạn số từ 1 đến 9. |
| Gửi bài thiếu `answerText` | HTTP 200, 3 điểm | HTTP 200, 3 điểm | API truyền chuỗi rỗng sang gRPC. |
| Gửi JSON sai cú pháp | HTTP 400 | HTTP 400 | API cấu hình Minimal API trả mã lỗi HTTP khi đọc request thất bại, kể cả ở chế độ Development. |
| Dừng dịch vụ chấm rồi gửi bài | HTTP 503, `Unavailable` | HTTP 503, `DeadlineExceeded` | Lời gọi qua kênh đã dùng hết hạn sau 3 giây khi dịch vụ dừng. API chuyển lỗi RPC thành 503. |

Hai solution build với 0 lỗi và 0 cảnh báo. Kết quả trên lấy từ các chương trình console, PowerShell và các yêu cầu HTTP chạy cục bộ. Workspace chỉ có PDF, thiếu `KiemThu/KichBanTest.cs` được nhắc trong bài giảng.
