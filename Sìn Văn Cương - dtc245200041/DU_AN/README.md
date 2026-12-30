# Đề tài 09 — Hệ thống Đặt lịch khám & Quản lý Hàng đợi (An Tâm Care)

Hệ thống phân tán hoàn chỉnh theo giáo trình **Phát triển ứng dụng phân tán (Chương 1–9)** sử dụng **.NET 10**, **MySQL 8.4 (Laragon)**, **RESTful API**, **SignalR**, **GraphQL (HotChocolate)**, **gRPC**, **RabbitMQ** và **Docker Compose**.

## 1. Cấu trúc thư mục

```text
DU_AN/
├── MySystem.slnx
├── compose.yaml
├── .env.example
├── database/                # 001_schema.sql, 002_seed.sql (MySQL 8.4 / Laragon)
├── docker/                  # Multi-stage Dockerfiles cho 4 service
├── docs/                    # Kiến trúc, API, Message Contracts, DB Design, Testing Report
└── src/
    ├── Booking.Contracts/   # DTOs, .proto, RabbitMQ topology, MySQL bootstrap, PBKDF2
    ├── Schedule.Grpc/       # gRPC nội bộ (HTTP/2: 5201, Health: 5211)
    ├── Booking.Api/         # REST + GraphQL + gRPC Client + Outbox + Web UI (HTTP: 5225)
    ├── Queue.Worker/        # RabbitMQ Consumer cấp số nguyên tử (Health: 5203)
    ├── Notification.Api/    # RabbitMQ Subscriber + SignalR Hub /hubs/queue (HTTP: 5202)
    └── Booking.Client/      # Console client kiểm thử luồng E2E
```

## 2. Tài khoản Demo

| Vai trò | Email | Mật khẩu |
|---|---|---|
| Bệnh nhân | `benhnhan@antam.vn` | `Patient@123` |
| Bác sĩ (Nhi khoa) | `bs.vy@antam.vn` | `Doctor@123` |
| Nhân viên / Lễ tân | `staff@antam.vn` | `Staff@123` |
| Quản trị viên | `admin@antam.vn` | `Admin@123` |

## 3. Chạy nhanh với Laragon (Native)

1. Mở **Laragon**, bấm **Start All** để bật MySQL cổng `3306` (`User=root`, mật khẩu rỗng). Database `antam_queue`, schema, dữ liệu mẫu và tài khoản demo sẽ được `Booking.Api` tự động khởi tạo.
2. Bật **RabbitMQ** tại `127.0.0.1:5672` (hoặc chạy riêng `docker run -d --name antam-rabbitmq -p 5672:5672 -p 15672:15672 rabbitmq:3-management`).
3. Mở 4 terminal và chạy:
   ```powershell
   dotnet run --project src/Schedule.Grpc
   dotnet run --project src/Queue.Worker
   dotnet run --project src/Notification.Api
   dotnet run --project src/Booking.Api
   ```
4. Truy cập:
   - Giao diện Web: `http://localhost:5225`
   - Swagger API: `http://localhost:5225/swagger`
   - GraphQL IDE: `http://localhost:5225/graphql`
   - Health: `http://localhost:5225/health/ready`, `http://localhost:5202/health/ready`, `http://localhost:5203/health/ready`, `http://localhost:5211/health/ready`

## 4. Chạy toàn bộ bằng Docker Compose

```powershell
Copy-Item .env.example .env
docker compose up -d --build
docker compose ps
```

## 5. Xem thêm tài liệu

- [docs/architecture.md](docs/architecture.md) — Sơ đồ tổng thể, MEP, CAP, Design for Failure
- [docs/api-documentation.md](docs/api-documentation.md) — Danh sách REST, GraphQL, SignalR
- [docs/message-contracts.md](docs/message-contracts.md) — `.proto`, Queue, Exchange, DLQ
- [docs/database-design.md](docs/database-design.md) — Thiết kế MySQL 8.4 & chống đặt/cấp trùng
- [docs/testing-report.md](docs/testing-report.md) — Báo cáo kết quả build & kiểm thử
