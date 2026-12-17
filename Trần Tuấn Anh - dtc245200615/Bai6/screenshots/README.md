# Ảnh minh chứng Bài 6

Hiện có hai ảnh đầu ra từ lệnh build; file `.txt` cạnh mỗi ảnh lưu nguyên log terminal để đối chiếu. Ảnh PNG được dựng từ log thực tế, không phải ảnh chụp desktop.

- `01-taskqueuedemo-build.png`: `dotnet build TaskQueueDemo.slnx --no-restore`.
- `02-edusubmit-build.png`: `dotnet build AsyncQueueSubmissionSystem.slnx --no-restore`.

## Ba ảnh runtime nên chụp khi RabbitMQ chạy

1. **Message đang chờ trong queue:** RabbitMQ Management UI ở trang Queues, queue `demo.task.queue`, `Ready = 5`, `Unacked = 0`. Trước đó chạy `dotnet run --project src/MessageSender -- 5`.
2. **Worker xử lý và ack:** chụp terminal `TaskProcessor` có log `Nhan` rồi `Xong ... ack`, cùng UI cho thấy `Ready = 0`, `Unacked = 0`. Có thể đặt cửa sổ terminal và Management UI cạnh nhau.
3. **EduSubmit trả 202 và worker chấm:** đặt response của POST `/api/submissions` (status `202 Accepted`, `Processing`) cạnh terminal `Grading.Worker` có log `Da cham submission ...`. Dùng request trong `AsyncQueueSubmissionSystem/requests.http`.

Máy hiện tại chưa có Docker/RabbitMQ, nên ba ảnh runtime này chưa thể chụp trung thực ở đây. Lệnh khởi động broker và các lệnh chạy demo nằm trong [hướng dẫn Bài 6](../README.md).
