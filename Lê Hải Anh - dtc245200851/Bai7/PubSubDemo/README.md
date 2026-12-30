# PubSubDemo
Chạy từ thư mục này. RabbitMQ riêng Bài 7 ở localhost:5674.

```powershell
dotnet build
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
dotnet run --project src/EventPublisher
dotnet run --project src/EventPublisher -- dup
dotnet run --project src/EventPublisher -- v2
dotnet run --project src/EventPublisher -- order.created.v2
```
Mỗi lệnh subscriber dùng terminal riêng. Mặc định bật chống trùng. Chỉ dùng `--no-dedup` để tái hiện PT4b. Đổi broker qua `RabbitMQ__HostName`, `RabbitMQ__Port`.
