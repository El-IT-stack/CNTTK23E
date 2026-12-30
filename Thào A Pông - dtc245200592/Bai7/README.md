# Bài 7 – Event-driven và Pub/Sub

**Sinh viên:** Thào A Pông  
**MSSV:** dtc245200592

## Phần 1 – Chuẩn bị và cách test

### Kiểm tra môi trường

| Mã | Nội dung | Kết quả |
| --- | --- | --- |
| P0-1 | .NET SDK | 10.0.404 |
| P0-2 | RabbitMQ Overview | `rabbit@rmq-dtc245200592`; chỉ có các exchange mặc định |
| P0-3 | REST Client trong VS Code | Đã cài |

RabbitMQ đang chạy bằng Docker với image `rabbitmq:3-management`, hostname `rmq-dtc245200592`, cổng AMQP `5672` và trang quản trị `15672`.

### Cấu trúc bài làm

- `PubSubDemo/` – Phần 2 của giáo trình.
- `EventDrivenNotificationSystem/` – thư mục để dành cho Phần 3; hiện chưa có mã nguồn.
- `anh/` – ảnh minh chứng B1–B7.

### Cách chạy RabbitMQ

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200592 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Trang quản trị: `http://localhost:15672` (tài khoản mặc định `guest` / `guest`).
