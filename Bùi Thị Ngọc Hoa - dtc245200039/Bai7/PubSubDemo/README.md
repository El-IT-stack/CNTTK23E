## Bước 2 – Hợp đồng sự kiện và MSSV
![Kết quả Bước 2](images/buoc2.png)
## Bước 3 – Publisher kết nối RabbitMQ và khai báo exchange
Publisher kết nối tới `demo.events` (type: `topic`, durable: `true`).

![Kết quả Bước 3](images/buoc3.png)
## Bước 4 – Publisher phát 5 sự kiện
Publisher phát 5 sự kiện vào exchange `demo.events` khi chưa có subscriber (0 hàng đợi, tin nhắn bị mất).

![Kết quả Bước 4](images/buoc4.png)
## Bước 5 – Subscriber tạo hàng đợi riêng và đăng ký theo mẫu (chưa nhận tin)
Hai subscriber tạo hàng đợi tạm (`exclusive: true`, `autoDelete: true`) và bind vào exchange `demo.events` với mẫu `order.*` và `#`. Khi publisher phát 5 sự kiện:
- `demo.subscriber.order.star`: Ready `3`, Consumers `0`
- `demo.subscriber.hash`: Ready `5`, Consumers `0`

![Kết quả Bước 5](images/buoc5.png)
## Bước 6 – Subscriber nhận tin và ack
Chạy 3 subscriber (`order.*`, `user.*`, `#`) và 1 publisher phát 5 sự kiện:
- `order.*` nhận 3 tin (`order.created`, `order.paid`, `order.shipped`)
- `user.*` nhận 2 tin (`user.registered`, `user.updated`)
- `#` nhận đủ 5 tin (trùng `EventId` với hai cửa sổ trên, chứng minh exchange tạo bản sao)
- Trên RabbitMQ Management UI (`Exchanges` → `demo.events` → `Bindings`): đủ 3 dòng `#`, `order.*`, `user.*`

![Kết quả 4 cửa sổ Terminal Bước 6](images/buoc6-1.png)
![Bindings demo.events Bước 6](images/buoc6-2.png)

## Bước 7 – Chống xử lý trùng (Idempotency) và các chế độ phát
Bổ sung `ConcurrentDictionary<string, byte>` để lưu `EventId` đã xử lý ở subscriber và mở rộng các chế độ phát (`all`, `dup`, `v2`, `<routing-key> <count>`) ở publisher:
- **P7-1 (`-- dup`):** Phát 2 lần cùng `EventId` (`EVT-0039-f170d6`), subscriber nhận lần 1 và bỏ qua lần 2 nhưng vẫn ack.
- **P7-2 (`-- v2`):** Phát sự kiện `v2.0` có thêm trường `Priority`, subscriber cũ vẫn đọc bình thường (tương thích tiến).
- **P7-3 (khóa `exclusive`):** Chạy subscriber thứ 2 cùng mẫu `order.*` báo lỗi `RESOURCE_LOCKED`.

![Kết quả Bước 7](images/buoc7-1.png)