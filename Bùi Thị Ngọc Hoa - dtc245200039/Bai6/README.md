# Bài 6: RabbitMQ và Worker Service

Sinh viên: **Bùi Thị Ngọc Hoa** – `dtc245200039`

## Cấu trúc thư mục

- `TaskQueueDemo/`: Demo hàng đợi công việc với RabbitMQ (`Messaging.Contracts`, `MessageSender`, `TaskProcessor`), xử lý `BasicQos`, `BasicAckAsync`, `BasicNackAsync` (`requeue=true/false`), ưu tiên xử lý theo `Priority` và thống kê số việc xong / số lần `nack` khi dừng worker.
- `AsyncQueueSubmissionSystem/`: Hệ thống nộp bài bất đồng bộ qua RabbitMQ (`EduSubmit.Contracts`, `Submission.Api` trả `202 Accepted`, `Grading.Worker` chấm bài giả lập 2 giây rồi mới `ack`).

## Tài liệu chi tiết từng phần

- Xem chi tiết và minh chứng `TaskQueueDemo` tại [`TaskQueueDemo/README.md`](TaskQueueDemo/README.md).
- Xem chi tiết và minh chứng `AsyncQueueSubmissionSystem` tại [`AsyncQueueSubmissionSystem/README.md`](AsyncQueueSubmissionSystem/README.md).

## Lệnh build và chạy

```powershell
# 1. TaskQueueDemo
cd TaskQueueDemo
dotnet build TaskQueueDemo.slnx
dotnet run --project src/TaskProcessor/TaskProcessor.csproj
dotnet run --project src/MessageSender/MessageSender.csproj -- 2 "Viec khan" 3

# 2. AsyncQueueSubmissionSystem
cd ../AsyncQueueSubmissionSystem
dotnet build AsyncQueueSubmissionSystem.slnx
dotnet run --project src/Submission.Api/Submission.Api.csproj
dotnet run --project src/Grading.Worker/Grading.Worker.csproj
```
