# Bài thực hành 5 - gRPC

## Thông tin sinh viên
- Họ tên: Đặng Quốc Trung
- MSSV: dtc245200016
- Lớp: CNTT K23E
- SDK: .NET 10.0.102

## Cấu trúc và build
- `CalcGrpc/CalcGrpc.slnx`: CalcGrpcService và CalcGrpcClient.
- `GrpcSubmissionSystem/GrpcSubmissionSystem.slnx`: Grading.GrpcService, Submission.GrpcApi và Submission.GrpcClient.
- Hợp đồng: `CalcGrpc/src/CalcGrpcService/Protos/calculator.proto`, `GrpcSubmissionSystem/src/Grading.GrpcService/Protos/grading.proto`.

```powershell
dotnet build CalcGrpc/CalcGrpc.slnx --tl:off
dotnet build GrpcSubmissionSystem/GrpcSubmissionSystem.slnx --tl:off
```

Chạy lần lượt ba dịch vụ trên các cửa sổ riêng: CalcGrpcService ở `http://localhost:5200`, Grading.GrpcService ở `http://localhost:5101`, Submission.GrpcApi ở `http://localhost:5000`. NuGet theo bài giảng: Grpc.AspNetCore 2.85.0, Google.Protobuf 3.36.2, Grpc.Net.Client 2.85.0, Grpc.Tools 2.86.0.

## Nhật ký 16 bước
CalcGrpc B1–B8: tạo solution; viết proto; sinh stub; hiện thực bốn phép tính; đăng ký gRPC/HTTP2; gọi unary; kiểm lỗi/deadline/hủy; server streaming. EduSubmit E1–E8: tạo solution; grading.proto; dịch vụ chấm; đăng ký channel/client DI; REST gọi gRPC; kiểm tra điểm/log; gọi gRPC trực tiếp và đo byte; phá thử cùng BT1 GetSubmissionHistory.

## Kết quả chạy
CalcGrpc: Add(10,20)=30, Subtract(10,3)=7, Multiply(7,8)=56, Divide(100,4)=25. Chia 0 trả InvalidArgument; deadline quá hạn trả DeadlineExceeded; hủy trả Cancelled; máy chủ tắt trả Unavailable. Streaming bảng 7 nhận đủ 10 dòng. Bảng 9 với deadline 700 ms nhận thực tế 4 dòng rồi DeadlineExceeded. Number=10 trả InvalidArgument. Sqrt(16)=4; Sqrt(-4) trả InvalidArgument, `So am khong co can bac hai.`

REST cổng 5000 gọi gRPC thật cổng 5101: bài mẫu được 8 điểm, grader `Grading.GrpcService`. Câu trả lời dài 2, 20, 80 ký tự lần lượt được 3, 6, 10 điểm. Thiếu answerText được chuẩn hóa thành chuỗi rỗng, không gây 500. Grading tắt hoặc URL sai trả 503; Grading chỉ bật HTTP/1.1 cũng trả 503 kèm HTTP_1_1_REQUIRED.

BT1 gọi `/edusubmit.grading.GradingService/GetSubmissionHistory`. Kho lịch sử dùng ConcurrentDictionary/ConcurrentQueue và ghi thời gian UTC sau mỗi lần chấm thành công. Kiểm thử gRPC trực tiếp: SV001 có 2 bản ghi, SV002 có 1, SV999 có danh sách rỗng, student_id rỗng trả InvalidArgument.

## Đo JSON và Protobuf
Đo cùng thông điệp; số Protobuf gồm payload và 5 byte khung gRPC.

| Hướng | JSON | Protobuf |
|---|---:|---:|
| Request | 134 byte | 79 byte |
| Reply | 127 byte | 84 byte |
| Tổng | 261 byte | 163 byte |

Tổng Protobuf bằng 62.5% JSON trong lần đo này. Protobuf không gửi tên trường nên payload gọn; phép đo không bao gồm header HTTP/2, TCP hay toàn bộ lưu lượng mạng.

## Năm câu hỏi thiết kế
1. Ranh giới: Submission.GrpcApi gọi nội bộ Grading.GrpcService; client ngoài gọi REST. API đợi kết quả chấm.
2. Thủ tục: GradeSubmission unary; BT1 GetSubmissionHistory unary trả danh sách.
3. Request gồm submission_id=1, assignment_id=2, student_id=3, answer_text=4; reply gồm submission_id=1, score=2, feedback=3, grader=4. ID/điểm int32; nội dung string.
4. Lỗi: InvalidArgument cho dữ liệu sai; Unavailable khi máy chủ tắt; DeadlineExceeded quá hạn; Cancelled khi hủy. API đặt deadline 3 giây và truyền RequestAborted.
5. Grading nghe localhost:5101 qua HTTP/2. API đọc GradingUrl trong cấu hình, dùng channel singleton. Proto đặt phía Grading; Grading dùng GrpcServices=Server, API và console dùng Client.

Submission.GrpcApi vừa cung cấp Web API, vừa gọi gRPC nên cần client stub. REST/JSON là giao tiếp bên ngoài; gRPC/Protobuf là giao tiếp nội bộ với hợp đồng sinh mã. Kết quả byte cho thấy Protobuf gọn hơn trong payload đã đo, chưa tính overhead giao vận.

## Phá thử CalcGrpc
| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| HTTP/1.1 vào 5200 | Bị từ chối | HTTP 400 | Chỉ nhận HTTP/2. |
| Đổi field number a/b phía client tạm | Subtract/Divide sai | -7 và 0.04 | Wire dùng số trường; đã khôi phục. |
| Đổi tên trường, giữ số | Kết quả đúng | Phép tính vẫn đúng | Tên không truyền trên dây; đã khôi phục. |
| Đổi Add thành Cong | Build lỗi | CS0115 override | Chữ ký sinh từ RPC; đã khôi phục. |
| Bỏ cấu hình HTTP/2 | RPC lỗi | HTTP_1_1_REQUIRED | gRPC không TLS cần HTTP/2. |
| Tắt máy chủ | Unavailable | Unavailable | Không có dịch vụ lắng nghe. |
| Number=10 | InvalidArgument | InvalidArgument | Server kiểm tra miền dữ liệu. |

## Kiểm thử và requests.http
Không tìm thấy `KiemThu/KichBanTest.cs`. `KiemThuBoSung.ps1` đạt 28/28 ca tự kiểm thử; đây không phải bộ 24 ca chính thức. `GrpcSubmissionSystem/requests.http` có 9 request: GET /, POST hợp lệ, câu ngắn, thiếu answerText, JSON lỗi, thiếu Content-Type, sai method, ngưỡng 80 ký tự, và ca 503 (tắt Grading, giữ API). Kết quả chạy lần lượt: 200, 200, 200, 200, 400, 415, 405, 200, 503.

## Ảnh minh chứng
Ảnh được chụp từ cửa sổ PowerShell thật. Tạo lại bằng `powershell -NoProfile -ExecutionPolicy Bypass -File .\capture-bai5.ps1`.

### CalcGrpc
![CalcGrpc build](anh/calc-build.png)
![CalcGrpc server và log](anh/calc-server.png)
![Unary và lỗi](anh/calc-unary-errors.png)
![Streaming đủ 10 dòng](anh/calc-streaming.png)
![Deadline streaming](anh/calc-stream-deadline.png)
![Sqrt](anh/calc-sqrt.png)

### EduSubmit
![EduSubmit build](anh/edu-build.png)
![Grading server](anh/edu-grading-server.png)
![Submission API](anh/edu-submission-api.png)
![REST gọi gRPC](anh/edu-rest-grpc.png)
![gRPC trực tiếp, byte và history](anh/edu-direct-grpc.png)
![requests.http](anh/edu-requests-http.png)
![503 khi Grading tắt](anh/edu-error-503.png)
![Kiểm thử 28/28](anh/bai5-kiem-thu.png)
