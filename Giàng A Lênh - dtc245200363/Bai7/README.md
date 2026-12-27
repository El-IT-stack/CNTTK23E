# Bài 7 – Giàng A Lênh (dtc245200363)

## Nội dung
- `PubSubDemo`: topic exchange, publisher, ba subscriber (`order.*`, `user.*`, `#`), ack/idempotency và các chế độ `dup`/`v2`.
- `EventDrivenNotificationSystem`: REST submission API → RabbitMQ job queue → grading worker → topic event → Notification API → SignalR client.

## Yêu cầu
.NET 10 SDK, Docker Desktop và RabbitMQ Management.

## Chạy RabbitMQ
Mở một terminal riêng:
```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200363 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```
Management UI: http://localhost:15672 (guest/guest).

## PubSubDemo
Từ `PubSubDemo`, mở bốn terminal. Chạy từng lệnh subscriber ở một terminal riêng, sau đó publisher ở terminal thứ tư:
```powershell
dotnet restore
dotnet build
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
dotnet run --project src/EventPublisher
```
Thử chống trùng và tương thích phiên bản (publisher chạy ở terminal khác):
```powershell
dotnet run --project src/EventPublisher -- dup
dotnet run --project src/EventPublisher -- v2
dotnet run --project src/EventPublisher -- order.created.v2 3
```

## EduSubmit 7.3
Từ `EventDrivenNotificationSystem`, chạy restore/build rồi mở bốn terminal riêng:
```powershell
dotnet restore
dotnet build
```
Chạy mỗi lệnh dưới đây trong terminal riêng, theo thứ tự API, Notification API, worker, client:
```powershell
dotnet run --project src/Submission.Api
dotnet run --project src/Notification.Api
dotnet run --project src/Grading.Worker
dotnet run --project src/Submission.RealtimeClient
```
Các ca HTTP nằm trong `EventDrivenNotificationSystem/requests.http`. API dùng cổng 5200/5300. Mã bài đầu tiên là `36301`. Thư mục `anh` dành cho ảnh chụp ca test.
