# EduSubmit gRPC — Phần 3

## Luồng xử lý

```text
PowerShell / REST Client
        │ REST + JSON :5000
        ▼
Submission.GrpcApi
        │ gRPC + Protobuf, deadline 3 giây
        ▼
Grading.GrpcService :5101 (HTTP/2)
```

Máy khách bên ngoài chỉ gọi REST. `Submission.GrpcApi` kiểm tra JSON, đổi dữ liệu thành message Protobuf, gọi `Grading.GrpcService`, rồi trả kết quả JSON. Dịch vụ chấm chỉ mở endpoint gRPC nội bộ.

## Cấu trúc và hợp đồng

- `src/Grading.GrpcService/Protos/grading.proto` là hợp đồng duy nhất.
- Server dùng `GrpcServices="Server"`; `Submission.GrpcApi` và `Submission.GrpcClient` tham chiếu cùng `.proto` với `GrpcServices="Client"`.
- `Grading.GrpcService` kế thừa lớp `GradingServiceBase` được sinh; `Submission.GrpcApi` giữ `GrpcChannel` và `GradingServiceClient` trong DI.
- `GetSubmissionHistory` là BT1 bắt buộc. Lịch sử hiện được giữ trong bộ nhớ của tiến trình dịch vụ chấm; khởi động lại dịch vụ sẽ xóa lịch sử.
- API cấp mã bài nộp tăng dần từ 1001. Console gRPC dùng mã kiểm tra 9001 để không trùng với các mã do API cấp.

### Năm câu hỏi thiết kế

1. **Ranh giới:** `Submission.GrpcApi` gọi dịch vụ chấm bên trong hệ thống; trình duyệt và ứng dụng chỉ thấy REST. API cần đợi điểm để trả kết quả nên dùng RPC unary đồng bộ về logic.
2. **Thủ tục:** `GradeSubmission` và BT1 `GetSubmissionHistory` đều unary. Tệp hợp đồng đặt tại project máy chủ; hai project phía gọi sinh mã client từ đúng tệp đó.
3. **Thông điệp:** yêu cầu chấm có `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `answer_text = 4`. Kết quả chấm có `submission_id = 1`, `score = 2`, `feedback = 3`, `grader = 4`. History có `student_id = 1`; `HistoryReply` gồm `student_id = 1` và `records = 2`. Mỗi `GradeRecord` có mã bài nộp, mã bài tập, mã sinh viên, điểm, nhận xét và thời gian chấm.
4. **Lỗi và thời gian:** API đặt deadline 3 giây và truyền `HttpContext.RequestAborted` xuống gRPC. JSON thiếu trường bắt buộc bị từ chối HTTP 400; lỗi nội bộ gRPC hoặc quá hạn được đổi thành HTTP 503.
5. **Kết nối:** URL gRPC đọc từ `GradingUrl` trong `appsettings.json` (mặc định `http://localhost:5101`). Grading dùng Kestrel HTTP/2; API bên ngoài dùng HTTP/JSON ở cổng 5000.

## Build và chạy

Cần .NET 10 SDK. Từ thư mục `GrpcSubmissionSystem`:

```powershell
dotnet build GrpcSubmissionSystem.slnx
```

Build hoàn tất với 0 lỗi. Lần restore cuối có cảnh báo `NU1900` do nguồn dữ liệu kiểm tra lỗ hổng của NuGet không truy cập được; các gói đã restore và biên dịch thành công.

Mở ba terminal như tài liệu. Terminal 1:

```powershell
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101
```

Terminal 2:

```powershell
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000
```

Terminal 3 gửi bài qua REST:

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub sinh ma tu dong"}'
```

Kết quả đã chạy là điểm 8, `grader = Grading.GrpcService`. Câu trả lời `ok` được 3 điểm. Các ca REST nằm trong [requests.http](requests.http): GET `/`, nộp đúng, câu trả lời ngắn, thiếu `answerText`, `studentId` trống, JSON sai cú pháp và gọi lại khi dịch vụ chấm tắt.

Để gọi gRPC trực tiếp, mở terminal khác khi Grading đang chạy:

```powershell
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101
```

Console gọi `GradeSubmission`, sau đó gọi BT1 `GetSubmissionHistory`. Kết quả quan sát được gồm ba bản ghi trong lần chạy đã kiểm tra, cùng mã/điểm/thời gian chấm.

## Đo JSON và Protobuf

Console dùng cùng dữ liệu cho hai dạng, với câu trả lời UTF-8 dài 60 byte. Đoạn Protobuf cộng 5 byte khung gRPC; không tính HTTP headers hay TLS.

| Nội dung | JSON | Protobuf | Tỷ lệ Protobuf/JSON |
| --- | ---: | ---: | ---: |
| Yêu cầu | 134 B | 79 B | 59% |
| Phản hồi | 127 B | 84 B | 66% |

Với yêu cầu mẫu, Protobuf nhỏ hơn 41%. Đây là kích thước nội dung thông điệp, không phải phép đo tổng byte trên socket.

## Phá thử đã chạy

| Thao tác | Dự đoán trước khi chạy | Kết quả thực tế | Giải thích |
| --- | --- | --- | --- |
| Bỏ `answerText` | HTTP 400 | HTTP 400 | API kiểm tra JSON trước khi gọi dịch vụ chấm. |
| Gửi JSON sai cú pháp | HTTP 400 | HTTP 400 | ASP.NET Core không bind được request body. |
| Dừng `Grading.GrpcService`, gửi bài hợp lệ | HTTP 503 | HTTP 503; phần detail là `gRPC DeadlineExceeded` | Lời gọi nội bộ có deadline 3 giây; API chuyển lỗi gRPC thành 503 thay vì 500. |
| Mở `http://localhost:5101/` bằng HTTP/1.x | HTTP 400 | HTTP 400 Bad Request | Cổng 5101 chỉ nhận HTTP/2 gRPC, không phục vụ trình duyệt. |

`GetSubmissionHistory` lưu dữ liệu trong RAM để minh họa BT1; chưa có database hay lưu bền qua lần khởi động.
