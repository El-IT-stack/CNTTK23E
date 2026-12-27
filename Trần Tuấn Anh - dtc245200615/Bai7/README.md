# Bài 7 – Event-driven và Pub/Sub với RabbitMQ

MSSV dùng trong mã nguồn: `dtc245200615` (4 số cuối: `0615`). Mã bài nộp đầu tiên là `61501`.

## Cấu trúc

- `PubSubDemo`: publisher phát vào topic exchange `demo.events`; subscriber bind `order.*`, `user.*` hoặc `#` vào hàng đợi riêng.
- `EventDrivenNotificationSystem`: Submission.Api gửi job chấm qua RabbitMQ; Grading.Worker chấm xong phát `submission.graded`; Notification.Api lưu và đẩy SignalR.
- `EventDrivenNotificationSystem/src/Analytics.Worker`: subscriber bổ sung đếm `submission.received` và `submission.graded` (BT1).
- `anh`: chỗ để lưu ảnh tự chụp theo yêu cầu bài.

## Chuẩn bị RabbitMQ

Mở Docker Desktop rồi chạy trong PowerShell:

```powershell
docker rm -f edusubmit-rabbitmq 2>$null
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200615 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Trang quản trị: http://localhost:15672 (guest / guest). Giữ cửa sổ Docker chạy.

## Phần 2 – PubSubDemo

```powershell
cd PubSubDemo
dotnet build
```

Mở ba terminal và chạy subscriber trước, mỗi lệnh một terminal:

```powershell
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
```

Terminal thứ tư phát 5 sự kiện:

```powershell
dotnet run --project src/EventPublisher
```

Kết quả: subscriber `order.*` nhận 3 tin, `user.*` nhận 2, `#` nhận 5. Chế độ phá thử: `dotnet run --project src/EventPublisher -- dup` (gửi trùng EventId), `-- v2` (thêm trường Priority), hoặc `-- order.created.v2` (routing key ba cấp). Subscriber giữ EventId đã xử lý trong RAM.

## Phần 3 – EduSubmit 7.3

```powershell
cd ..\EventDrivenNotificationSystem
dotnet build
```

Mở 3 terminal:

```powershell
dotnet run --project src/Submission.Api
dotnet run --project src/Notification.Api
dotnet run --project src/Grading.Worker
dotnet run --project src/Analytics.Worker
```

Gửi bài bằng REST Client trong `requests.http` (ca 3), hoặc mở terminal thứ tư:

```powershell
dotnet run --project src/Submission.RealtimeClient
```

API trả 202 ngay. Sau khoảng 2 giây, Notification.Api nhận event và client SignalR in điểm. Chỉnh `@id` trong requests.http theo ID mới nếu đã gửi nhiều lần; mỗi lần khởi động lại Submission.Api, bộ đếm trong RAM quay về `61501`.

Notification.Api cũng ghi mỗi event thành một dòng `notifications.jsonl`; nếu ghi file thất bại, message bị nack không requeue như BT3 yêu cầu.

## Ca kiểm tra và ảnh

- PubSub: xác nhận số tin 3 / 2 / 5; xem exchange `demo.events` có ba binding.
- EduSubmit: GET health hai API, POST trả 202, GET trạng thái `Processing`, GET notification trả kết quả `Graded`; endpoint ID không tồn tại trả 404.
- Ảnh tài liệu cần có: `B1.png` (broker + Overview), `B2.png` (ba subscriber và publisher), `B3.png` (bindings), `B4.png` và `B5.png` (SignalR), `B6.png` (REST Client), `B7.png` (Analytics.Worker), `PT1.png`, `PT2a.png`, `PT2b.png`, `PT3.png`, `PT4a.png`, `PT4b.png` (phá thử). Ảnh được chụp từ các lần chạy thật khi Docker Desktop và RabbitMQ hoạt động.

## Nhật ký kiểm thử và tự chấm

| Hạng mục | Kết quả hiện có | Trạng thái |
|---|---|---|
| Build PubSubDemo | 0 warning, 0 error | Đạt |
| Build EduSubmit 7.3 (6 project, gồm Analytics.Worker) | 0 warning, 0 error | Đạt |
| PubSub với order.* / user.* / # | Nhận lần lượt 3 / 2 / 5 event | Đạt |
| PubSub duplicate, v2, wildcard PT1 | Duplicate bị bỏ, v2 đọc được; `order.created.v2` chỉ khớp `order.#` | Đạt |
| EduSubmit ca REST 1–8 | 200, 200, 202, Processing, Graded/8, 404, 404, 400 | Đạt |
| SignalR end-to-end | Client nhận submission 61501, score 8 | Đạt |
| PT2 durable queue | Notification tắt: Ready 2; bật lại: nhận cả hai, Ready 0 | Đạt |
| PT3 sai routing key | Worker xử lý job nhưng Notification GET 404, client không nhận signal | Đạt |
| PT4 idempotency | Bật: cùng EventId xử lý 1 lần; bỏ chặn: xử lý 2 lần | Đạt |
| BT1 Analytics.Worker / BT3 JSONL | In received + graded; tệp JSONL ghi event | Đạt |
| Ảnh B1–B7/PT | Đã lưu ảnh chụp từ các lần chạy thật | Đạt; B1/B3 là cửa sổ Docker/RabbitMQ CLI thay cho trang quản trị |

Tự đánh giá: **9/10**. Hai solution build sạch; PubSub, đủ 8 ca REST, SignalR, PT1–PT4 và BT1/BT3 đã chạy thật. Ảnh B1–B7 và PT1–PT4 đã lưu; B1/B3 chụp trạng thái broker/binding bằng Docker/RabbitMQ CLI thay vì trang quản trị RabbitMQ, nên trừ 1 điểm phần trình bày. Đây là điểm tự ước lượng, không phải điểm chính thức vì PDF hướng dẫn không đưa bảng phân bổ điểm.

### Kết quả phá thử đã chạy

- PT1: routing key `order.created.v2` có ba từ; `order.*` không nhận, `order.#` nhận.
- PT2: khi Notification.Api tắt, queue durable giữ 2 event (Ready 2); mở lại nhận cả hai (Ready 0).
- PT3: routing key tạm sửa thành `submission.grade`; worker vẫn ack job, Notification không nhận, client im lặng và GET notification trả 404. Đã khôi phục `submission.graded`.
- PT4: idempotency bật thì cùng EventId được xử lý một lần; tạm bỏ khối chống trùng thì cùng EventId được in hai lần. Đã khôi phục chống trùng.

## Ghi chú độ tin cậy

Các store trong ví dụ là bộ nhớ tiến trình theo tài liệu hướng dẫn. PubSub dùng queue exclusive tạm; Notification dùng queue durable riêng. Worker publish event trước khi ack job. EventId chống trùng của PubSub chỉ tồn tại đến khi subscriber dừng.
