# Bài 7 – Publish/Subscribe với RabbitMQ (PubSubDemo + EduSubmit 7.3)

- Sinh viên: Nguyễn Công Vĩnh – MSSV: dtc251200016 – Lớp: CNTT K23
- Môn: Phát triển ứng dụng phân tán – GV: TS. Dương Thu Mây
- RabbitMQ chạy bằng Docker với hostname `rmq-dtc251200016` (cluster `rabbit@rmq-dtc251200016`)

## 1. Cấu trúc thư mục

```
Bai7/
├── anh/                              B1–B6, PT1, PT2a, PT2b, PT3, PT4a, PT4b
├── PubSubDemo/                       Phần 2: EventContracts, EventPublisher, EventSubscriber
└── EventDrivenNotificationSystem/    Phần 3: EduSubmit.Contracts, Submission.Api (5200),
                                      Grading.Worker, Notification.Api (5300),
                                      Submission.RealtimeClient, requests.http
```

## 2. Cách chạy

```
docker run --name edusubmit-rabbitmq --hostname rmq-dtc251200016 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

PubSubDemo (trong thư mục `PubSubDemo`):
```
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
dotnet run --project src/EventPublisher            # hoặc: -- dup | -- v2 | -- order.created.v2
```

EduSubmit 7.3 (trong thư mục `EventDrivenNotificationSystem`, mỗi lệnh một terminal):
```
dotnet run --project src/Submission.Api
dotnet run --project src/Notification.Api
dotnet run --project src/Grading.Worker
dotnet run --project src/Submission.RealtimeClient
```

## 3. Kết quả kiểm thử

| Phần | Ca | Kết quả | Ảnh |
|---|---|---|---|
| Chuẩn bị | P0-1, P0-2 | ĐẠT – cluster `rabbit@rmq-dtc251200016` | B1 |
| PubSubDemo | P1 … P5 | ĐẠT – exchange `demo.events` (topic), lệch loại → 406, broker tắt → BrokerUnreachable, phát khi chưa ai bind → mất | |
| PubSubDemo | P6 | ĐẠT – `order.*` nhận 3, `user.*` nhận 2, `#` nhận 5, cùng EventId ở nhiều cửa sổ | B2, B3 |
| PubSubDemo | P7-1 … P7-3 | ĐẠT – tin trùng bị bỏ qua, sự kiện v2.0 vẫn đọc được, mở thêm `order.*` → RESOURCE_LOCKED | |
| EduSubmit | E1 … E3 | ĐẠT – API trả 202, mã bài 1601, job nằm chờ (Ready 1) | |
| EduSubmit | E4, E5 | ĐẠT – worker chấm (score=8), phát `submission.graded`; chưa có binding → sự kiện mất | |
| EduSubmit | E6 | ĐẠT – Notification.Api nhận và lưu, ca 5 từ 404 → 200 Graded | |
| EduSubmit | E7, E8 | ĐẠT – hub SignalR sẵn sàng; máy khách nhận `SignalR: submission 1601 da cham xong, score=8` sau ~2 giây | B4, B5 |
| EduSubmit | requests.http ca 1–8 | ĐẠT – 200, 200, 202, 200 Processing, 200 Graded, 404, 404, 400 | B6 |

## 4. Phá thử

### PT1 – Wildcard `*` và `#` (ảnh PT1)
- Thao tác: chạy `order.*` và `order.#`, phát `-- order.created.v2`.
- Dự đoán: em không kịp ghi dự đoán trước khi chạy ca này.
- Kết quả thật: chỉ cửa sổ `order.#` in dòng `Nhan`; cửa sổ `order.*` không nhận gì.
- Giải thích: routing key `order.created.v2` có 3 từ (order, created, v2). Dấu `*` chỉ khớp đúng 1 từ sau `order.` nên `order.*` không khớp; dấu `#` khớp 0 hoặc nhiều từ nên `order.#` khớp. Exchange chỉ chép tin vào hàng đợi có mẫu khớp, nên chỉ cửa sổ `order.#` nhận.

### PT2 – Tắt Notification.Api (ảnh PT2a, PT2b)
- Thao tác: Ctrl+C Notification.Api, gửi ca 3 hai lần, xem tab Queues, rồi chạy lại Notification.Api.
- Dự đoán: Worker không báo lỗi, thông báo sẽ không được gửi tới Notification.Api.
- Kết quả thật: worker không báo lỗi (vẫn "Da phat event"); hàng đợi `edusubmit.notifications.submission-graded` giữ Ready 2; bật lại thì Notification.Api nhận ngay 2 sự kiện (1603, 1604), hàng đợi về 0.
- Giải thích: hàng đợi của Notification.Api đã được tạo và bind vào exchange từ trước (Bước 6), và là hàng đợi bền (durable, không autoDelete). Khi Notification.Api tắt, hàng đợi vẫn còn, exchange vẫn chép sự kiện vào đó nên tin nằm chờ (Ready 2); bật lại thì Notification.Api lấy ra xử lý ngay. Khác P4-3: lúc đó chưa có hàng đợi nào bind nên exchange bỏ tin. Worker không lỗi vì worker chỉ gửi lên exchange, không biết và không cần biết ai nhận.

### PT3 – Sai routing key `submission.grade` (ảnh PT3)
- Thao tác: sửa routingKey trong Grading.Worker thành `"submission.grade"`, chạy lại worker và máy khách.
- Dự đoán: nhãn khớp, thư vẫn nằm ở đó.
- Kết quả thật: worker không báo lỗi (vẫn in "Da phat event"); Notification.Api không nhận sự kiện; máy khách in "Qua thoi gian cho thong bao SubmissionGraded." sau 15 giây. Đã sửa lại routing key đúng.
- Giải thích: `submission.grade` không khớp với khóa bind `submission.graded` (thiếu 1 chữ), nên exchange không tìm được hàng đợi nào và bỏ tin, giống P4-3. Worker không báo lỗi vì việc gửi lên exchange vẫn thành công (mandatory: false nên RabbitMQ không báo lại khi tin không tới được đâu). Notification.Api không nhận sự kiện nên không đẩy SignalR, máy khách chờ hết 15 giây. Đây là lỗi "im lặng", vì vậy tên routing key nên để chung trong Contracts.

### PT4 – Bỏ khối chống trùng (ảnh PT4a, PT4b)
- Thao tác: phát `-- dup` khi có khối `if (!processedIds.TryAdd(...))`, rồi comment khối đó và phát lại.
- Dự đoán: em không kịp ghi dự đoán trước khi chạy ca này.
- Kết quả thật: có khối → cùng EventId in "Nhan" 1 lần rồi "Bo qua trung lap"; bỏ khối → cùng EventId in "Nhan" 2 lần. Đã bỏ comment lại.
- Giải thích: RabbitMQ giao tin ít nhất một lần nên một sự kiện có thể tới hai lần. Khối `TryAdd` ghi EventId vào sổ, gặp lại EventId cũ thì bỏ qua (vẫn ack). Bỏ khối đi thì tin trùng bị xử lý hai lần. Nếu đó là sự kiện "đã thanh toán" thì khách có thể bị trừ tiền hoặc ghi nhận thanh toán hai lần.
