# Bai 6 – RabbitMQ Worker

**Họ và tên:** Hà Đức Minh  
**Mã sinh viên:** DTC245200002

Phạm vi chỉ gồm hai phần thực hành trong tài liệu:

- **Phần 2 – PI 6.2 – Tiết 2–3:** `TaskQueueDemo`: mở connection, khai báo queue, gửi JSON, nhận trong Worker Service và chỉ ACK sau khi xử lý xong.
- **Phần 3 – PI 6.3 – Tiết 4–5:** `EduSubmit`: API nhận bài trả `202 Accepted`, sau đó `Grading.Worker` lấy job và chấm ở tiến trình nền.

Không gồm các phần mở rộng của bài khác.

## 1. Yêu cầu

- .NET 9 SDK.
- Docker Desktop đang chạy.
- RabbitMQ.Client `7.2.2`.

## 2. Khởi động RabbitMQ

Lệnh theo tài liệu:

```powershell
docker run --name edusubmit-rabbitmq -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Nếu container đã được tạo từ trước:

```powershell
docker start edusubmit-rabbitmq
```

RabbitMQ Management: http://localhost:15672, tài khoản `guest` / `guest`.

## 3. Phần 2 – TaskQueueDemo

Các project tương ứng với tài liệu:

```text
src/Messaging.Contracts
src/MessageSender
src/TaskProcessor
```

Các lệnh khởi tạo trong tài liệu:

```powershell
dotnet new sln -n TaskQueueDemo --format slnx
dotnet new classlib -n Messaging.Contracts -o src/Messaging.Contracts
dotnet new console -n MessageSender -o src/MessageSender
dotnet new worker -n TaskProcessor -o src/TaskProcessor
dotnet sln add src/Messaging.Contracts src/MessageSender src/TaskProcessor
dotnet add src/MessageSender reference src/Messaging.Contracts
dotnet add src/TaskProcessor reference src/Messaging.Contracts
dotnet add src/MessageSender package RabbitMQ.Client --version 7.2.2
dotnet add src/TaskProcessor package RabbitMQ.Client --version 7.2.2
```

Chạy worker trước, sau đó gửi 5 message:

```powershell
dotnet run --project src/TaskProcessor
dotnet run --project src/MessageSender
```

Chạy hai cửa sổ `TaskProcessor` để quan sát worker cạnh tranh. Kiểm tra queue:

```powershell
docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged durable
```

Worker dùng `autoAck: false`, `prefetchCount: 1`, ACK sau `Task.Delay` hoàn thành. Nếu dừng worker giữa lúc xử lý, message chưa ACK sẽ được RabbitMQ giao lại.

## 4. Phần 3 – EduSubmit

Các project tương ứng với tài liệu:

```text
src/EduSubmit.Contracts
src/Submission.Api
src/Grading.Worker
```

Chạy worker và API ở hai terminal:

```powershell
dotnet run --project src/Grading.Worker
dotnet run --project src/Submission.Api --urls http://localhost:5000
```

Gửi bài bằng file `requests.http` hoặc PowerShell:

```powershell
Invoke-RestMethod http://localhost:5000/api/submissions -Method Post `
  -ContentType 'application/json' `
  -Body '{"assignmentId":6,"studentId":"SV001","answerText":"RabbitMQ worker"}'
```

API trả `202 Accepted`, `submissionId` và `statusUrl`. API chỉ nhận và publish job; việc chấm diễn ra trong `Grading.Worker` với thời gian chờ riêng rồi mới ACK message.

## 5. Build kiểm tra

```powershell
dotnet build TaskQueueDemo.slnx --configuration Release
```
