# Bài 7 – Event-driven và Pub/Sub

**Sinh viên:** Dương Văn Thịnh
**MSSV:** `dtc245200501`
**Mã bài nộp đầu tiên:** `50101` (`int.Parse("0501") * 100 + 1`)
**Mã sự kiện:** `EVT-0501-<6 ký tự>`

## Nội dung

- `PubSubDemo`: publisher phát các event vào topic exchange `demo.events`; subscriber bind các hàng đợi riêng theo `order.*`, `user.*` hoặc `#`. Hỗ trợ chế độ `dup` và `v2`.
- `EventDrivenNotificationSystem`: Submission.Api nhận bài và trả 202, phát `submission.received`; Grading.Worker chấm rồi phát `submission.graded`; Notification.Api lưu thông báo, ghi từng event vào `notifications.jsonl` và gửi qua SignalR; Analytics.Worker đếm bài đã nhận và đã chấm.

## Chạy RabbitMQ

Nếu container RabbitMQ chưa chạy, mở terminal riêng và chạy:

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200501 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Trang quản trị: <http://localhost:15672> (`guest` / `guest`). Trong môi trường hiện tại RabbitMQ đang chạy dưới tên `edusubmit-rabbitmq-bai7`.

## PubSubDemo

Từ `PubSubDemo`:

```powershell
dotnet build
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
dotnet run --project src/EventPublisher
```

Kỳ vọng: `order.*` nhận 3 tin, `user.*` nhận 2, `#` nhận đủ 5. Chạy riêng các ca:

```powershell
dotnet run --project src/EventPublisher -- dup
dotnet run --project src/EventPublisher -- v2
dotnet run --project src/EventPublisher -- order.created.v2
```

## EduSubmit 7.3

Từ `EventDrivenNotificationSystem`, build trước khi khởi chạy:

```powershell
dotnet build
```

Chạy các dịch vụ cần thiết trong các terminal riêng:

```powershell
dotnet run --project src/Submission.Api
dotnet run --project src/Notification.Api
dotnet run --project src/Grading.Worker
```

Terminal tiếp theo chạy client:

```powershell
dotnet run --project src/Submission.RealtimeClient
```

`Submission.Api` nghe cổng 5200; `Notification.Api` nghe cổng 5300. Có thể chạy các ca HTTP bằng REST Client trong `requests.http`. Đợi khoảng 3 giây giữa ca nộp bài và truy vấn kết quả.

`Analytics.Worker` là tiến trình bổ sung cho phần BT1; chạy riêng khi cần kiểm tra thống kê:

```powershell
dotnet run --project src/Analytics.Worker
```

Sau khi có event chấm điểm, `Notification.Api` thêm một dòng JSON vào `src/Notification.Api/notifications.jsonl`. Nếu không ghi được file, worker ghi lỗi, từ chối message và không gửi SignalR cho event đó. `Analytics.Worker` có hàng đợi bền riêng bind cả `submission.received` và `submission.graded`, rồi in số bài đã nhận và số bài đã chấm kể từ khi worker khởi động.

BT3: nếu không ghi được file, worker `BasicNack` với `requeue: false` để tránh lặp vô hạn cùng một message khi lỗi ghi file là lỗi cấu hình/quyền truy cập kéo dài; môi trường production nên cấu hình dead-letter queue để không làm mất message bị từ chối.

## Ảnh minh chứng

Các ảnh đã được đổi tên theo checklist và đặt trong thư mục [`anh`](anh). Ảnh PT1 được lưu từ ảnh chụp màn hình đã gửi trong cuộc trò chuyện; các ảnh khác được giữ nguyên nội dung, chỉ đổi tên.

| Ảnh | Nội dung | Tình trạng |
|---|---|---|
| [B1.png](anh/B1.png) | RabbitMQ Overview, node `rabbit@rmq-dtc245200501` | Đã có |
| [B2.png](anh/B2.png) | Ba subscriber `order.*`, `user.*`, `#` và publisher; kết quả 3/2/5 | Đã có |
| [B3.png](anh/B3.png) | Exchange `demo.events` và ba bindings | Đã có |
| [B4.png](anh/B4.png) | Các tiến trình EduSubmit; client nhận kết quả qua SignalR | Đã có |
| [B5.png](anh/B5.png) | RabbitMQ Connections có `Grading.Worker-dtc245200501` và `Notification.Api-dtc245200501` | Đã có |
| [B6.png](anh/B6.png) | REST Client nhận kết quả `Graded` cho submission `50103`, điểm 8 | Đã có |
| B7.png | Analytics.Worker in `submission.received` và `submission.graded` | Còn thiếu |
| [PT1.png](anh/PT1.png) | `order.#` nhận `order.created.v2`; `order.*` không nhận | Đã có |
| PT2a.png | Notification queue có 2 tin Ready, 0 Consumers khi Notification.Api dừng | Còn thiếu |
| PT2b.png | Notification.Api khởi động lại và xử lý tin đang chờ | Còn thiếu |
| PT3.png | Thử routing key sai và client hết thời gian chờ | Còn thiếu |
| PT4a.png | Chống trùng bật: cùng EventId chỉ xử lý một lần | Còn thiếu |
| PT4b.png | Chống trùng tắt tạm: cùng EventId được xử lý hai lần | Còn thiếu |

Ảnh B1 hiện cho thấy đúng tên node trên trang Overview; nếu giảng viên yêu cầu cả lệnh tạo container trong cùng ảnh, cần chụp bổ sung phần terminal. Theo checklist B1–B7 và PT1–PT4 ở trên, bộ ảnh hiện chưa đầy đủ: còn thiếu B7, PT2a, PT2b, PT3, PT4a và PT4b.

## Kết quả kiểm thử đã chạy

- Hai solution build thành công, 0 warning và 0 error (SDK đang dùng là .NET 10 preview).
- Các ca 1–9 trong `requests.http`: 200, 200, 202, Processing, Graded (điểm 8), 404, 404, 400, 200.
- Luồng client SignalR đã nhận kết quả submission `50101`, điểm 8. Analytics đã in đủ hai event cho mã này; `notifications.jsonl` có event đã chấm.
- PT1: routing key `order.created.v2` có 3 từ; `order.#` nhận, `order.*` không nhận. `*` khớp đúng một từ, `#` khớp không hoặc nhiều từ.
- PT2: khi Notification.Api tắt, hai event chấm được giữ trong queue bền (`Ready=2`, `Consumers=0`); bật lại thì xử lý cả hai và queue trở về `Ready=0`.
- PT3: khi worker phát nhầm routing key `submission.grade`, worker không báo lỗi broker nhưng client hết 15 giây và không nhận SignalR. Routing key đã được khôi phục.
- PT4: bật chống trùng thì cùng `EventId` được xử lý một lần; tắt tạm thì được xử lý hai lần. Code chống trùng đã được khôi phục.
- BT3: đã khóa tệp JSONL để tạo lỗi ghi; Notification.Api ghi IOException, trả 404 cho event đó và queue không requeue message. `requeue: false` tránh lặp vô hạn khi lỗi lưu trữ kéo dài; môi trường thật nên cấu hình dead-letter queue để giữ message lỗi thay vì bỏ.

README này mô tả cách chạy, kết quả kiểm thử và tình trạng ảnh minh chứng; nếu lớp có mẫu báo cáo riêng, hãy đối chiếu và chuyển nội dung sang mẫu đó trước khi nộp. Các ảnh PT3/PT4 là kết quả thí nghiệm; routing key và khối chống trùng đã được khôi phục trong source sau khi chạy thử.
