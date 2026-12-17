# Bài 6 – Phần 3: EduSubmit

Phần này áp dụng RabbitMQ vào hệ thống nộp bài:

`Submission.Api nhận JSON → publish SubmissionJob → trả HTTP 202`  
`Grading.Worker nhận job → chấm theo tốc độ riêng → publish GradingResult`.

API còn lắng nghe queue kết quả để cập nhật trạng thái trong bộ nhớ. Vì vậy có thể gọi GET sau khi worker chấm xong.

## 1. Chạy RabbitMQ

```powershell
docker run -d --hostname rabbit --name rabbitmq `
  -p 5672:5672 -p 15672:15672 `
  rabbitmq:3-management
```

## 2. Build

Chạy trong `C:\Code_demo\Bai6\EduSubmit`:

```powershell
dotnet build AsyncQueueSubmissionSystem.slnx
```

## 3. Chạy đúng ba cửa sổ

Cửa sổ 1 – worker chấm bài:

```powershell
dotnet run --project .\src\Grading.Worker
```

Cửa sổ 2 – API nhận và xếp việc:

```powershell
dotnet run --project .\src\Submission.Api --urls http://localhost:5000
```

Cửa sổ 3 – gửi bài, API phải trả `202 Accepted`:

```powershell
$body = @{
  assignmentId = 1
  studentCode = "SV001"
  repositoryUrl = "https://github.com/example/edusubmit"
  answerText = "RabbitMQ cho phép API xep bai vao hang doi de worker cham bai o nen."
} | ConvertTo-Json

$accepted = Invoke-RestMethod -Method Post `
  -Uri http://localhost:5000/api/submissions `
  -ContentType "application/json" `
  -Body $body

$accepted
Invoke-RestMethod -Uri "http://localhost:5000/api/submissions/$($accepted.submissionId)"
```

`POST /api/submissions` không chờ chấm bài. Worker tự xử lý, chỉ ACK job sau khi đã phát kết quả chấm. Gọi lại URL trong `Location` sau khoảng hai giây để thấy `status: graded`, `score` và `feedback`.

Có thể dùng thêm `requests.http` trong thư mục này với REST Client của VS Code/Visual Studio để gửi cùng các request trên.
