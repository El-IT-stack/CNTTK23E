# Báo cáo Kiểm thử Thực tế — Đề tài 09 (An Tâm Care)

Ngày kiểm thử: `2026-12-23`

## 1. Kết quả biên dịch Solution (`MySystem.slnx`)

- `dotnet restore MySystem.slnx` -> **Thành công (6/6 project)**
- `Booking.Contracts` -> **0 Error** (Protobuf `.proto` generate gRPC Client/Server stub OK)
- `Schedule.Grpc` -> **0 Error**
- `Queue.Worker` -> **0 Error**
- `Notification.Api` -> **0 Error**
- `Booking.Api` -> **0 Error**
- `Booking.Client` -> **0 Error**

## 2. Kết quả Smoke Test các dịch vụ đang chạy thực tế

| Dịch vụ / Endpoint | Kết quả | Ghi chú |
|---|---|---|
| `Booking.Api GET /health` | **HTTP 200** | Trả JSON trạng thái `Healthy`, `rabbitMqConnected` |
| `Booking.Api GET /api/config` | **HTTP 200** | Trả đúng `notificationHubUrl`, `graphqlUrl`, `swaggerUrl` |
| `Booking.Api GET /` (Web UI) | **HTTP 200** | `29,891 bytes` — Giao diện An Tâm Care |
| `Booking.Api GET /css/app.css` | **HTTP 200** | `1,705 bytes` |
| `Booking.Api GET /js/app.js` | **HTTP 200** | `40,782 bytes` |
| `Booking.Api GET /images/doctor-1.png` | **HTTP 200** | `1,292,919 bytes` |
| `Booking.Api GET /swagger/v1/swagger.json` | **HTTP 200** | `21,634 bytes` OpenAPI spec đầy đủ |
| `Booking.Api POST /graphql` | **HotChocolate Active** | Introspection bị khóa ở chế độ Production (bật khi `ASPNETCORE_ENVIRONMENT=Development`) |
| `Booking.Api GET /health/ready` | **HTTP 503 (expected)** | Báo chính xác MySQL/RabbitMQ chưa bật trong môi trường kiểm thử |
| `Schedule.Grpc GET /health` (port health) | **HTTP 200** | `Healthy` |
| `Queue.Worker GET /health` | **HTTP 200** | `Healthy`, tự retry kết nối RabbitMQ khi bị mất |
| `Notification.Api GET /health` | **HTTP 200** | `Healthy`, tự retry kết nối RabbitMQ khi bị mất |

## 3. Hạng mục cần bật hạ tầng ngoài để test E2E đầy đủ

Trong môi trường máy hiện tại lúc kiểm thử:
- **Laragon (`D:\laragon\bin\mysql\mysql-8.4.3-winx64`)**: Đã cài sẵn nhưng dịch vụ MySQL cổng `3306` chưa khởi động.
- **RabbitMQ (`5672`/`15672`)**: Chưa chạy.
- **Docker daemon**: CLI `29.10.2` có sẵn nhưng Docker Desktop engine chưa bật.

### Kịch bản kiểm thử E2E sau khi bật Laragon MySQL + RabbitMQ

1. Chạy `.\run-all.ps1` (hoặc `docker compose up -d --build`).
2. Xác nhận 4 endpoint `/health/ready` trả **HTTP 200**.
3. Chạy `dotnet run --project src/Booking.Client` để kiểm thử tự động: Login → SignalR `/hubs/queue` → `GET /doctors` → `GET /doctors/1/slots` (gRPC) → `POST /appointments` (`202 Accepted`) → `Queue.Worker` cấp số → `Notification.Api` đẩy `QueueTicketIssued`.
4. Kiểm thử trên trình duyệt tại `http://localhost:5225` với 4 tài khoản demo (`benhnhan@antam.vn`, `bs.vy@antam.vn`, `staff@antam.vn`, `admin@antam.vn`).
5. Kiểm thử chịu lỗi: tắt `Queue.Worker`, đặt lịch (vẫn nhận `202 Accepted`, message nằm bền vững ở `appointments.issue-number`), bật lại `Queue.Worker` → tự xử lý tiếp và đẩy số thứ tự qua SignalR.
