# Bài 7 — Event-driven và pub/sub với RabbitMQ

**Sinh viên:** Hoàng Xuân Đoàn (`dtc245200226`)

## Thành phần

- `PubSubDemo/`: EventContracts, EventPublisher và EventSubscriber (3 project).
- `EventDrivenNotificationSystem/`: EduSubmit.Contracts, Submission.Api, Grading.Worker, Notification.Api và Submission.RealtimeClient (5 project).
- `EventDrivenNotificationSystem/requests.http`: 8 ca REST chính theo hướng dẫn.
- `anh/`: ảnh minh chứng cần nộp. Chỉ đưa ảnh chụp thao tác và kết quả chạy thật vào đây.

Trong bài Bài 7 có 8 project tổng cộng, gồm 4 ứng dụng chạy độc lập và 4 project thư viện/hợp đồng. Không đưa thư mục `bin/` và `obj/` vào Git.

## Chạy

Khởi động RabbitMQ theo hướng dẫn Bài 7, sau đó chạy từng lệnh trong terminal riêng. Từ `PubSubDemo/`:

```powershell
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
dotnet run --project src/EventPublisher
```

Từ `EventDrivenNotificationSystem/`, chạy `Submission.Api`, `Notification.Api`, `Grading.Worker` và `Submission.RealtimeClient` bằng bốn terminal. Hai API dùng cổng 5200 và 5300. Có thể chạy toàn bộ kiểm tra HTTP trong `requests.http` bằng REST Client.

## Ba câu giải thích

1. `Submission.Api` trả `202 Accepted` sau khi lưu trạng thái `Processing` và gửi job vào `edusubmit.grading.jobs`, nên HTTP không cần đợi chấm xong.
2. `Grading.Worker` phát sự kiện `submission.graded` lên topic exchange; `Notification.Api` nhận bản tin qua queue riêng và gửi thông báo đến nhóm SignalR theo mã bài nộp.
3. Worker phát sự kiện trước khi ACK job để RabbitMQ có thể giao lại job nếu worker dừng giữa chừng; do đó subscriber cần xử lý sự kiện lặp an toàn.

## Ảnh minh chứng chạy đúng

| Mã | Nội dung cần thấy | Ảnh |
|---|---|---|
| CD1 | Bốn terminal: Submission.Api, Notification.Api, Grading.Worker và client nhận SignalR | Chưa có ảnh chụp chạy thật |
| CD2 | RabbitMQ Management thể hiện exchange, queue và kết nối dịch vụ | Chưa có ảnh chụp chạy thật |

## Bảng phá thử

| Mã | Thao tác | Kết quả cần ghi sau khi chạy | Giải thích | Ảnh |
|---|---|---|---|---|
| PT1 | Chạy subscriber `order.*` và `order.#`, phát `order.created.v2` | Ghi subscriber nào nhận sự kiện | `*` khớp đúng một từ; `#` khớp không hoặc nhiều từ | Chưa có ảnh chụp chạy thật |
| PT2a | Dừng Notification.Api, gửi hai bài, xem queue và worker | Ghi số tin Ready và trạng thái worker | Queue durable giữ tin trong lúc consumer dừng | Chưa có ảnh chụp chạy thật |
| PT2b | Bật lại Notification.Api | Ghi việc queue được tiêu thụ và thông báo được gửi | Consumer nối lại và nhận các tin còn trong queue | Chưa có ảnh chụp chạy thật |
| PT3a | Đổi routing key worker thành `submission.grade`, chạy lại | Ghi log worker sau khi chấm | Routing key không khớp binding `submission.graded` | Chưa có ảnh chụp chạy thật |
| PT3b | Chạy client và chờ hết 15 giây | Ghi kết quả client | Notification.Api không nhận event nên client hết thời gian đợi | Chưa có ảnh chụp chạy thật |
| PT4a | Bật `order.*`, phát `dup` khi kiểm tra EventId còn bật | Ghi số lần nhận/xử lý cùng EventId | Subscriber bỏ qua lần lặp nhưng vẫn ACK để RabbitMQ bỏ tin | Chưa có ảnh chụp chạy thật |
| PT4b | Comment đoạn kiểm tra EventId rồi phát `dup` lần nữa | Ghi số lần cùng EventId được xử lý | Không còn kiểm tra idempotency nên cả hai bản được xử lý | Chưa có ảnh chụp chạy thật |

## Trạng thái tiêu chí chấm

| Tiêu chí | Trạng thái hiện tại |
|---|---|
| Project | Có 8 project: 4 ứng dụng và 4 project thư viện/hợp đồng |
| requests.http | Có 8 ca |
| README | Có 3 câu giải thích và bảng phá thử |
| Ảnh CD1, CD2, PT1, PT2a/b, PT3a/b, PT4a/b | Chưa có ảnh chụp chạy thật; mục ảnh chưa đạt |
| Ảnh ≤ 1 MB, có thao tác, kết quả, đường dẫn MSSV và mã commit ngắn | Chưa thể xác nhận đến khi có ảnh thật |
| Không có bin/obj trong commit | Đã cấu hình `.gitignore`; các thư mục build bị loại khi chuẩn bị gói |
| Git/PR | Nhánh nộp riêng; số commit và PR sẽ được xác nhận sau khi đẩy lên GitHub |

Mỗi ảnh cần được chụp sau khi chạy đúng thao tác, thấy cả kết quả, đường dẫn chứa `dtc245200226` và mã ngắn lấy bằng `git rev-parse --short HEAD`. Không dùng ảnh minh họa code làm bằng chứng chạy.
