# Kiến trúc Tổng thể — Đề tài 09: An Tâm Care (Chương 1–9)

## 1. Sơ đồ kiến trúc phân tán

Đường liền (`-->`) biểu diễn giao tiếp **đồng bộ**, đường nét đứt (`-.->`) biểu diễn thông điệp **bất đồng bộ**.

```mermaid
flowchart LR
    Client["Web / Console Client<br/>(An Tâm Care)"]
    API["Booking.Api<br/>REST + GraphQL + Outbox"]
    GRPC["Schedule.Grpc<br/>ClinicScheduleService"]
    DB[("MySQL 8.4<br/>(Laragon)")]
    MQ["RabbitMQ<br/>Queue + Topic Exchange"]
    Worker["Queue.Worker<br/>Cấp số nguyên tử"]
    Notif["Notification.Api<br/>SignalR Hub /hubs/queue"]

    Client -->|"HTTP/REST"| API
    Client -->|"GraphQL/HTTP"| API
    API -->|"gRPC/HTTP2"| GRPC
    GRPC -->|"SQL"| DB
    API -->|"SQL (Transaction + Outbox)"| DB
    API -.->|"AMQP (Job: appointments.issue-number)"| MQ
    MQ -.->|"AMQP (Manual ACK + Prefetch)"| Worker
    Worker -->|"SQL (FOR UPDATE + LAST_INSERT_ID)"| DB
    Worker -.->|"AMQP (Event: clinic.queue.events)"| MQ
    MQ -.->|"AMQP (Queue: notification.queue-events)"| Notif
    Notif -.->|"SignalR/WebSocket"| Client
```

## 2. Bảng thành phần, giao thức và MEP (Chương 1 & 9)

| Thành phần | Trách nhiệm | Giao thức | MEP |
|---|---|---|---|
| Client ↔ Booking.Api | Đặt lịch, hủy lịch, tra cứu, điều phối, quản trị | HTTP/REST | Request–Response |
| Dashboard ↔ Booking.Api | Đọc dữ liệu tổng hợp (`patientOverview`, `doctorDashboard`, `managementDashboard`) | GraphQL/HTTP | Request–Response |
| Booking.Api ↔ Schedule.Grpc | Tra cứu và kiểm tra nhanh slot bác sĩ nội bộ | gRPC/HTTP2 | Request–Response |
| Booking.Api → RabbitMQ | Outbox Dispatcher gửi job cấp số thứ tự | AMQP | Queue-based |
| RabbitMQ → Queue.Worker | Tiêu thụ job cấp số, idempotent, retry/DLQ | AMQP | Queue-based |
| Queue.Worker / API → Exchange | Phát sự kiện nghiệp vụ `clinic.queue.events` | AMQP | Pub/Sub |
| Exchange → Notification.Api | Subscriber nhận sự kiện trên queue riêng | AMQP | Pub/Sub |
| Notification.Api → Client | Đẩy cập nhật hàng đợi theo nhóm quyền | SignalR/WebSocket | Push/Streaming |

## 3. Nguyên tắc kiến trúc (Chương 9)

- **Loose Coupling:** `Booking.Api` không gọi trực tiếp `Queue.Worker` hay `Notification.Api`. Toàn bộ công việc nền và sự kiện đi qua RabbitMQ.
- **Independent Scalability:** Có thể tăng nhiều instance `Queue.Worker` mà vẫn không sinh số trùng nhờ khóa dòng và tăng nguyên tử trên `QueueCounters` tại MySQL.
- **Design for Failure:** Transactional Outbox (`OutboxMessages`), Retry có giới hạn + Exponential Backoff + Jitter, Dead Letter Queue (`appointments.issue-number.dlq`), Idempotency (`ProcessedMessages`), Graceful Shutdown và tự động kết nối lại ở Worker/SignalR.
- **CAP Theorem (CP cho đặt chỗ & cấp số):** Việc giữ slot (`DoctorSlots` + `ActiveSlotLock` unique key) và sinh số thứ tự (`QueueCounters`) ưu tiên **nhất quán mạnh (Consistency)** trong giao dịch MySQL. Trạng thái thông báo hiển thị trên UI theo hướng **nhất quán cuối cùng (Eventual Consistency)** qua `202 Accepted` + SignalR + đồng bộ lại bằng REST khi kết nối lại.
