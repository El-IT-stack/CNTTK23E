# BÀI 5 – gRPC

Bài 5 gồm hai project minh họa giao tiếp gRPC bằng Protocol Buffers:

- `CalcGrpc`: service tính toán với các RPC unary và server streaming.
- `GrpcSubmissionSystem`: service chấm bài gRPC, REST API chuyển tiếp bài nộp và client đo kích thước payload.

Yêu cầu: Windows 10/11 và .NET SDK 10. Các lệnh dưới đây chạy trong PowerShell từ thư mục `Bai5`. `dotnet restore` tải các package NuGet cần thiết.

## 1. CalcGrpc – tính toán và streaming

### Build

```powershell
dotnet restore .\CalcGrpc\CalcGrpc.slnx
dotnet build .\CalcGrpc\CalcGrpc.slnx
```

### Chạy service và client

Mở terminal thứ nhất để chạy gRPC service:

```powershell
dotnet run --project .\CalcGrpc\src\CalcGrpcService --launch-profile http
```

Service lắng nghe tại `http://localhost:5200`. Mở terminal thứ hai để chạy client:

```powershell
dotnet run --project .\CalcGrpc\src\CalcGrpcClient -- http://localhost:5200
```

Client thử `Add`, `Subtract`, `Multiply`, `Divide` và server streaming `MultiplicationTable`. Client cũng minh họa lỗi chia cho 0, deadline hết hạn và cancellation.

## 2. GrpcSubmissionSystem – chấm bài qua gRPC

### Build

```powershell
dotnet restore .\GrpcSubmissionSystem\GrpcSubmissionSystem.slnx
dotnet build .\GrpcSubmissionSystem\GrpcSubmissionSystem.slnx
```

### Chạy các service

Mở terminal thứ nhất để chạy grading service trên cổng `5101`:

```powershell
dotnet run --project .\GrpcSubmissionSystem\src\Grading.GrpcService -- --urls http://localhost:5101
```

Mở terminal thứ hai để chạy REST API trên cổng `5000`:

```powershell
dotnet run --project .\GrpcSubmissionSystem\src\Submission.GrpcApi -- --urls http://localhost:5000
```

API nhận `POST /api/submissions`, gọi grading service qua gRPC với deadline 3 giây và trả kết quả. Nếu gRPC gặp lỗi, API trả HTTP 503. OpenAPI được cung cấp tại `http://localhost:5000/openapi/v1.json`.

### Kiểm thử REST

Mở `GrpcSubmissionSystem\src\Submission.GrpcApi\requests.http` trong VS Code và chọn **Send Request**, hoặc gửi request bằng PowerShell:

```powershell
Invoke-RestMethod `
  -Uri 'http://localhost:5000/api/submissions' `
  -Method Post `
  -ContentType 'application/json' `
  -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
```

Service chấm theo độ dài câu trả lời sau khi `Trim()`:

| Độ dài | Điểm |
|---|---:|
| Từ 80 ký tự | 10 |
| Từ 40 ký tự | 8 |
| Từ 12 ký tự | 6 |
| Còn lại | 3 |

### Gọi gRPC trực tiếp và đo payload

Khi grading service đang chạy, mở terminal khác:

```powershell
dotnet run --project .\GrpcSubmissionSystem\src\Submission.GrpcClient -- http://localhost:5101
```

Client gọi `GradeSubmission` trực tiếp và so sánh kích thước JSON với Protobuf. Với câu trả lời mặc định, kết quả đã kiểm thử là:

| Dữ liệu | JSON | Protobuf (gồm 5 byte framing gRPC) |
|---|---:|---:|
| Request | 134 byte | 79 byte |
| Response | 127 byte | 84 byte |
| Tổng | 261 byte | 163 byte |

Kích thước thay đổi nếu nội dung request hoặc response thay đổi.

## 3. Các bước lấy ảnh minh chứng

Thực hiện theo thứ tự sau, chụp ảnh từng màn hình để nộp báo cáo. Mỗi terminal mới trong VS Code thường mở tại thư mục `git`, vì vậy **hãy chạy dòng `Set-Location` đầu tiên trong từng terminal** trước các lệnh `dotnet`. Nếu bỏ qua bước này, PowerShell sẽ báo `The provided file path does not exist`.

Đường dẫn thư mục Bài 5:

```powershell
Set-Location "C:\Users\duyva\OneDrive\Tài liệu\git\Bai-tap-trien-khai-phan-tan\Bai5"
```

### Ảnh 1 - Restore và build CalcGrpc

1. Mở PowerShell tại thư mục `Bai5`.
2. Chạy:

```powershell
Set-Location "C:\Users\duyva\OneDrive\Tài liệu\git\Bai-tap-trien-khai-phan-tan\Bai5"
dotnet restore .\CalcGrpc\CalcGrpc.slnx
dotnet build .\CalcGrpc\CalcGrpc.slnx
```

3. Chụp màn hình phần cuối khi thông báo `Build succeeded`.

### Ảnh 2 - CalcGrpc service

1. Mở terminal thứ nhất.
2. Chạy:

```powershell
Set-Location "C:\Users\duyva\OneDrive\Tài liệu\git\Bai-tap-trien-khai-phan-tan\Bai5"
dotnet run --project .\CalcGrpc\src\CalcGrpcService --launch-profile http
```

3. Chụp màn hình dòng cho biết service đang lắng nghe tại `http://localhost:5200`.

### Ảnh 3 - CalcGrpc client

1. Mở terminal thứ hai.
2. Chạy:

```powershell
Set-Location "C:\Users\duyva\OneDrive\Tài liệu\git\Bai-tap-trien-khai-phan-tan\Bai5"
dotnet run --project .\CalcGrpc\src\CalcGrpcClient -- http://localhost:5200
```

3. Chụp màn hình kết quả Add, Divide, lỗi chia cho 0 và multiplication table.

### Ảnh 4 - Build GrpcSubmissionSystem

Mở terminal mới rồi chạy:

```powershell
Set-Location "C:\Users\duyva\OneDrive\Tài liệu\git\Bai-tap-trien-khai-phan-tan\Bai5"
dotnet restore .\GrpcSubmissionSystem\GrpcSubmissionSystem.slnx
dotnet build .\GrpcSubmissionSystem\GrpcSubmissionSystem.slnx
```

Chụp màn hình kết quả `Build succeeded`.

### Ảnh 5 - Grading gRPC service

Mở terminal thứ nhất và chạy:

```powershell
Set-Location "C:\Users\duyva\OneDrive\Tài liệu\git\Bai-tap-trien-khai-phan-tan\Bai5"
dotnet run --project .\GrpcSubmissionSystem\src\Grading.GrpcService -- --urls http://localhost:5101
```

Chụp màn hình service đang chạy trên cổng `5101`.

### Ảnh 6 - REST API

Mở terminal thứ hai và chạy:

```powershell
Set-Location "C:\Users\duyva\OneDrive\Tài liệu\git\Bai-tap-trien-khai-phan-tan\Bai5"
dotnet run --project .\GrpcSubmissionSystem\src\Submission.GrpcApi -- --urls http://localhost:5000
```

Chụp màn hình API đang chạy trên cổng `5000`.

### Ảnh 7 - Gửi bài qua REST

Mở terminal thứ ba và chạy:

```powershell
Set-Location "C:\Users\duyva\OneDrive\Tài liệu\git\Bai-tap-trien-khai-phan-tan\Bai5"
Invoke-RestMethod `
  -Uri "http://localhost:5000/api/submissions" `
  -Method Post `
  -ContentType "application/json" `
  -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}' |
  Format-List
```

Chụp màn hình kết quả trả về gồm `submissionId`, `score`, `feedback` và `grader`. Gửi ảnh vào cuộc trò chuyện để lưu thành `Images\07-rest-result.png`.

### Ảnh 8 - gRPC client và đo payload

Khi grading service đang chạy, mở terminal thứ tư và chạy:

```powershell
Set-Location "C:\Users\duyva\OneDrive\Tài liệu\git\Bai-tap-trien-khai-phan-tan\Bai5"
dotnet run --project .\GrpcSubmissionSystem\src\Submission.GrpcClient -- http://localhost:5101
```

Chụp màn hình kết quả gọi `GradeSubmission` và bảng so sánh JSON/Protobuf.

## Phần điền ảnh minh chứng

Lưu các ảnh vào thư mục `Bai5\Images` theo tên gợi ý bên dưới, sau đó điền đúng tên file vào các dòng Markdown.

```text
Bai5/
└── Images/
    ├── 01-calc-build.png
    ├── 02-calc-service.png
    ├── 03-calc-client.png
    ├── 04-submission-build.png
    ├── 05-grading-service.png
    ├── 06-rest-api.png
    ├── 07-rest-result.png
    └── 08-grpc-client.png
```

### Hình 1 - Build CalcGrpc

![Build CalcGrpc](Images/01-calc-build.png)

### Hình 2 - CalcGrpc service

![CalcGrpc service](Images/02-calc-service.png)

### Hình 3 - CalcGrpc client

![CalcGrpc client](Images/03-calc-client.png)

### Hình 4 - Build GrpcSubmissionSystem

![Build GrpcSubmissionSystem](Images/04-submission-build.png)

### Hình 5 - Grading gRPC service

![Grading gRPC service](Images/05-grading-service.png)

### Hình 6 - REST API

![REST API](Images/06-rest-api.png)

### Hình 7 - Kết quả REST

![Kết quả REST](Images/07-rest-result.png)

### Hình 8 - gRPC client

![gRPC client](Images/08-grpc-client.png)
