# Vàng Văn Duy - 08 Hệ Thống Bưu Gửi Tuần 5

Ung dung mau theo kien truc phan tan trong de bai:

```text
Operator (requests.http) -> Tracking API -> SQLite
                                  |
                                  v
                              Outbox -> RabbitMQ -> Notification Service
                                                        |
                                                        v
                                                SignalR Customer Client
```

## Chuc nang

- Tao buu gui, sinh ma `PKG-...` va ghi su kien `Created`.
- Cap nhat trang thai/vi tri va luu lich su.
- Giao dien web responsive de quan ly bưu gui, tai khoan va vai tro.
- Dang nhap bang cookie bao mat; admin quan ly tai khoan, manager cap nhat van don, sender tao va theo doi van don cua minh, recipient theo doi van don duoc gui den.
- Tra cuu trang thai hien tai va toan bo lich su.
- Phat su kien qua transactional outbox den RabbitMQ, tu dong thu lai khi broker tam thoi khong san sang.
- Notification Service gui su kien den cac customer dang theo doi ma buu gui qua SignalR.
- Trang thai ho tro: `Created`, `InTransit`, `AtHub`, `Delivered`, `Failed`. Buu gui da giao khong the cap nhat tiep.

## Chay toan bo he thong bang Docker

Can Docker Desktop dang chay. Tai thu muc du an, chay:

```powershell
docker compose up --build
```

Dia chi:

- Web dashboard: <http://localhost:5080>
- Tracking API: <http://localhost:5080>
- Notification Service/SignalR: <http://localhost:5081/hubs/notifications>
- RabbitMQ management: <http://localhost:15672> (`tracking` / `tracking-local`)
- SQLite duoc luu ben vung trong volume `tracking_data`.

Dung he thong bang `Ctrl+C`; xoa container (khong xoa database volume) bang `docker compose down`.

## Theo doi thong bao realtime

Mo terminal khac tai thu muc nay. Lay `trackingCode` tu response cua request tao shipment trong `requests.http`, sau do chay:

```powershell
dotnet run --project src/Customer.Client -- http://localhost:5081 PKG-XXXXXXXXXXX
```

Client tu dong ket noi lai va dang ky theo doi ma buu gui lai sau khi reconnect.

## Chay tung project bang .NET

Can .NET SDK 10.0 va RabbitMQ. Neu da co RabbitMQ local, mac dinh cac project ket noi `amqp://guest:guest@localhost:5672/`; co the override bang bien moi truong `RabbitMQ__Uri`.

```powershell
dotnet restore
dotnet build
dotnet run --project src/Tracking.Api --urls http://localhost:5080
dotnet run --project src/Notification.Service --urls http://localhost:5081
```

Database mac dinh tao tai `src/Tracking.Api/tracking.db`; co the override `ConnectionStrings__Tracking`.
Mo <http://localhost:5080> lan dau de tao tai khoan Admin. Admin co the tao cac tai khoan Sender, Recipient, Manager va Admin; mat khau moi toi thieu 12 ky tu. API quan ly yeu cau dang nhap va token CSRF; tai khoan bi khoa hoac doi vai tro se can dang nhap lai.

## API

| Method | Endpoint | Mo ta |
|---|---|---|
| `POST` | `/shipments` | Tao buu gui; body gom `senderName`, `recipientName`, `origin`, `destination` |
| `GET` | `/shipments/{trackingCode}` | Tra cuu thong tin va trang thai moi nhat |
| `POST` | `/shipments/{trackingCode}/events` | Them su kien; body gom `status`, `location`, tuy chon `description`, `occurredAt` |
| `GET` | `/shipments/{trackingCode}/history` | Lay lich su theo thoi gian |
| `GET` | `/health` | Health check |

`/api/auth/login`, `/api/auth/me`, `/api/auth/logout`, `/api/admin/users` va `/api/shipments` duoc dung boi giao dien web. Cac endpoint quan ly van don yeu cau dang nhap; Admin/Manager xem va cap nhat tat ca, Sender/Recipient chi xem van don co lien ket tai khoan tuong ung. `occurredAt` neu bo trong se duoc server gan thoi diem UTC hien tai.

## SignalR

Hub endpoint: `/hubs/notifications`. Customer goi `WatchShipment(trackingCode)` sau khi ket noi va lang nghe event `ShipmentUpdated`. Moi su kien chi duoc gui vao group co ma tracking tuong ung.

Outbox dam bao thay doi shipment va thong diep can publish duoc ghi cung mot transaction SQLite. RabbitMQ message duoc gui persistent va xac nhan truoc khi danh dau da publish; trong truong hop service dung ngay sau publish, message co the duoc gui lai, nen client nen xu ly idempotent.
