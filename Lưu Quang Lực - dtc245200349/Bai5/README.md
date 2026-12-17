# Bài 5 - gRPC

Lưu Quang Lực - dtc245200349. .NET 10. Hai solution độc lập, không sửa Bài 4.

## Chạy CalcGrpc

Mở hai terminal tại thư mục Bai5:

```powershell
dotnet build CalcGrpc/CalcGrpc.slnx -m:1
dotnet run --no-build --project CalcGrpc/src/CalcGrpcService --urls http://localhost:5200
```

```powershell
dotnet run --no-build --project CalcGrpc/src/CalcGrpcClient -- http://localhost:5200
```

Máy khách kiểm tra bốn phép tính, chia 0, deadline, cancellation, Sqrt, bảng cửu chương, luồng bị cắt và Countdown. Máy chủ gRPC chỉ nhận HTTP/2; trình duyệt HTTP/1.1 không phải máy khách gRPC.

## Chạy EduSubmit

```powershell
dotnet build EduSubmit/GrpcSubmissionSystem/GrpcSubmissionSystem.slnx -m:1
dotnet run --no-build --project EduSubmit/GrpcSubmissionSystem/src/Grading.GrpcService --urls http://localhost:5101
```

Terminal thứ hai:

```powershell
dotnet run --no-build --project EduSubmit/GrpcSubmissionSystem/src/Submission.GrpcApi --urls http://localhost:5000
```

Terminal thứ ba:

```powershell
dotnet run --no-build --project EduSubmit/GrpcSubmissionSystem/src/Submission.GrpcClient -- http://localhost:5101
```

Dùng [requests.http](EduSubmit/requests.http) thử API REST. Đổi địa chỉ nội bộ bằng biến môi trường `GradingUrl` trước khi chạy API. Không tự tắt server khác đang giữ cổng.

## Năm câu hỏi thiết kế

1. Ranh giới: console Calc gọi dịch vụ tính toán; API nộp bài nhận REST bên ngoài rồi gọi dịch vụ chấm nội bộ và chờ kết quả.
2. Thủ tục: phép tính/chấm/lịch sử dùng unary. Bảng nhân và Countdown dùng server streaming vì một request có nhiều kết quả theo thời gian.
3. Thông điệp: hợp đồng trong `.proto`; giữ nguyên package và field number của đề. GradeRecord dùng submission_id 1, assignment_id 2, student_id 3, score 4, feedback 5, graded_at 6. Không đổi số sau khi triển khai.
4. Lỗi: InvalidArgument cho dữ liệu sai, deadline 3 giây ở lời gọi chấm; truyền RequestAborted xuống dịch vụ. API đổi RpcException thành ProblemDetails 503. Thiếu answerText trả 400 trước khi tạo Protobuf, tránh null gây 500.
5. Kết nối: 5200 Calc, 5101 Grading, 5000 REST. Server sinh lớp Base bằng GrpcServices=Server; API và console sinh client stub bằng Client. API giữ một GrpcChannel trong DI để tái sử dụng kết nối HTTP/2.

## Kiểm chứng

```powershell
python verify.py
```

Script chỉ dùng Python chuẩn; mở đúng ba server của bài nếu cổng trống, chạy hai máy khách, kiểm tra tám ca REST, dừng dịch vụ chấm để xác nhận 503, rồi dọn đúng các tiến trình đã mở. Dự đoán được lưu trước khi chạy tại [predictions.json](evidence/predictions.json); kết quả HTTP tại [rest-results.json](evidence/rest-results.json).

Log gốc: [Calc client](evidence/CalcGrpcClient.txt), [Edu client và số byte](evidence/Submission.GrpcClient.txt), [Calc server](evidence/CalcGrpcService.txt), [Grading server](evidence/Grading.GrpcService.txt). Không dùng số mẫu trong slide thay số đo thật.

Máy khách Edu đo byte JSON UTF-8 của DTO và CalculateSize()+5 của Protobuf, bao gồm khung gRPC 5 byte nhưng **không** bao gồm HTTP headers/TLS/byte trên socket. Không kết luận gRPC luôn nhanh hơn. Tham khảo [Microsoft: gRPC client và deadline](https://learn.microsoft.com/en-us/aspnet/core/grpc/client).

## Phá thử

| Thao tác | Dự đoán trước | Kết quả | Giải thích |
|---|---|---|---|
| Bỏ answerText | 400 | HTTP 400 | Kiểm tra null ở API trước Protobuf |
| JSON hỏng | 400 | HTTP 400 | Model binding từ chối |
| Không Content-Type | 415 | HTTP 415 | API cần application/json |
| GET /api/submissions | 405 | HTTP 405 | Chỉ MapPost |
| Tắt Grading | 503 | HTTP 503 | API bắt RpcException |

Lịch sử được giữ trong RAM, tách theo StudentId, mất khi restart. Đây là bài thực hành; chưa có xác thực/phân quyền và lưu database. Sqrt và BT1 GetSubmissionHistory đã cài; BT2 WatchSubmissions, BT3 benchmark 100 lần và BT4 notification.proto là mở rộng chưa cài. Không có mã KichBanTest.cs của giảng viên trong tệp PDF nên chưa tuyên bố đạt bộ chấm đó. Ảnh chụp hai cửa sổ theo slide 40 còn cần bổ sung; log không thay thế ảnh.

## Kết quả ngày 09/12/2026

Hai solution build thành công, 0 cảnh báo/0 lỗi. Calc client: 23 checks passed. Edu client: bốn ngưỡng điểm, lịch sử bốn bản ghi, tách sinh viên và student_id rỗng đều đạt; tám ca REST đạt. Khi dừng dịch vụ sau khi kênh đã kết nối, lần thử này nhận gRPC DeadlineExceeded và API trả 503 trong giới hạn deadline; không khẳng định luôn nhận Unavailable.

## Ảnh xuất từ log thực tế

Các ảnh sau được dựng từ log gốc, không phải ảnh chụp terminal trực tiếp và không thay thế minh chứng hai cửa sổ nếu giảng viên yêu cầu đúng hình thức đó.

![CalcGrpc](evidence/calc-results.png)

![EduSubmit gRPC và lịch sử](evidence/edu-results.png)

![Các ca REST](evidence/rest-results.png)

![Build](evidence/build-results.png)
