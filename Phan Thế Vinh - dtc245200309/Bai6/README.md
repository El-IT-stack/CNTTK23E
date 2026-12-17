# Bài 6: RabbitMQ Message Queue với .NET 10 (Windows Local)

Dự án gồm 2 solution .NET 10 kết nối trực tiếp tới dịch vụ RabbitMQ chạy local trên Windows (cổng AMQP `5672`, Management UI `http://localhost:15672`, **không dùng Docker / WSL 2**).

## Cấu trúc thư mục
- `TaskQueueDemo/`
  - `src/Messaging.Contracts/` — Contract `TaskMessage` & `RabbitMqSettings`
  - `src/MessageSender/` — Producer gửi task vào queue `demo.task.queue` (`durable=true`, `Persistent=true`)
  - `src/TaskProcessor/` — Consumer xử lý task từ `demo.task.queue` (`autoAck=false`, `BasicQos prefetch=1`)
- `AsyncQueueSubmissionSystem/`
  - `src/EduSubmit.Contracts/` — Contract nộp bài & chấm bài (`Priority` 1..3)
  - `src/Submission.Api/` — Web API cổng `5000` (`POST /api/submissions` trả `202 Accepted`, `GET /api/submissions/{id}`)
  - `src/Grading.Worker/` — Worker nền đọc từ `edusubmit.grading.jobs` (`durable=true`, `autoAck=false`, `BasicQos prefetch=1`)
- `requests.http` — Bộ test HTTP (>= 6 ca) cho `Submission.Api`
- `image/` — Thư mục chứa ảnh minh chứng kết quả chạy thực tế

---

## Kiểm tra RabbitMQ Local trên Windows
```powershell
Get-Service RabbitMQ
```
Đảm bảo dịch vụ ở trạng thái `Running`, cổng `5672` và `15672` đang mở.

---

## Hướng dẫn chạy

### Solution 1: `TaskQueueDemo`
```powershell
dotnet build D:\Code_demo\bai6\TaskQueueDemo
# Terminal 1: gửi 5 task vào queue demo.task.queue (chưa bật TaskProcessor để quan sát Ready = 5)
dotnet run --project D:\Code_demo\bai6\TaskQueueDemo\src\MessageSender -- 5

# Terminal 2: bật consumer xử lý lần lượt từng task (prefetch=1)
dotnet run --project D:\Code_demo\bai6\TaskQueueDemo\src\TaskProcessor
```

### Solution 2: `AsyncQueueSubmissionSystem`
```powershell
dotnet build D:\Code_demo\bai6\AsyncQueueSubmissionSystem
# Terminal 1: chạy Submission.Api ở cổng 5000
dotnet run --project D:\Code_demo\bai6\AsyncQueueSubmissionSystem\src\Submission.Api --urls http://localhost:5000

# Terminal 2: chạy Grading.Worker
dotnet run --project D:\Code_demo\bai6\AsyncQueueSubmissionSystem\src\Grading.Worker
```

---

## Minh chứng chạy thực tế (RabbitMQ Management UI)

### 1. `TaskQueueDemo` — 5 message sẵn sàng trên `demo.task.queue`
![demo-ready-5](image/demo-ready-5.png)

### 2. `AsyncQueueSubmissionSystem` — 3 job sẵn sàng trên `edusubmit.grading.jobs`
![edusubmit-ready-3](image/edusubmit-ready-3.png)

### 3. BT3 — Trước khi tắt dịch vụ / worker (messages tồn tại trong queue durable)
![bt3-truoc-khi-tat](image/bt3-truoc-khi-tat.png)

### 4. BT3 — Sau khi tắt và bật lại (message bền vững không mất)
![bt3-sau-khi-tat](image/bt3-sau-khi-tat.png)

---

## Bảng Phá thử (Negative & Resilience Testing)

| STT | Tình huống phá thử | Kết quả mong đợi | Kết quả thực tế |
| --- | --- | --- | --- |
| 1 | Gửi `POST /api/submissions` thiếu `answerText` (rỗng hoặc null) | API từ chối với `400 Bad Request`, không đẩy job vào queue | _(Điền sau khi chạy `requests.http` ca #7)_ |
| 2 | Gửi `POST /api/submissions` thiếu `studentId` (rỗng hoặc null) | API từ chối với `400 Bad Request`, không đẩy job vào queue | _(Điền sau khi chạy `requests.http` ca #6)_ |
| 3 | Gửi `POST /api/submissions` với `priority` ngoài khoảng `1..3` (vd: `5` hoặc `0`) | API từ chối với `400 Bad Request` kèm lỗi validation `priority` | _(Điền sau khi chạy `requests.http` ca #8)_ |
| 4 | Tắt `Grading.Worker` khi đang có job trong `edusubmit.grading.jobs`, sau đó bật lại | Job vẫn nằm trong queue (`durable=true`, `Persistent=true`) và được xử lý tiếp khi worker chạy lại | _(Điền sau khi kiểm chứng BT3)_ |
