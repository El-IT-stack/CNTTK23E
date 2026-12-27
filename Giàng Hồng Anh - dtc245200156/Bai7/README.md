# Bài 7 – Event-Driven và Pub/Sub với RabbitMQ

- **MSSV:** `dtc245200156`
- **RabbitMQ Node:** `rabbit@rmq-dtc245200156`
- **Mã bài nộp EduSubmit 7.3:** bắt đầu từ `15601` (`0156 * 100 + 1`)

## Cấu trúc thư mục

- `PubSubDemo/`: Phần 2 (Bước 1–7) – `EventContracts`, `EventPublisher` (có `all`, `dup`, `v2`, `<routingKey> <count>`), `EventSubscriber` (bind theo mẫu, ack, chống xử lý trùng bằng `ConcurrentDictionary`).
- `EventDrivenNotificationSystem/`: Phần 3 (Bước 1–9) & Phần 5 (BT1, BT3) – `EduSubmit.Contracts`, `Submission.Api` (cổng `5200`), `Grading.Worker`, `Notification.Api` (cổng `5300`, SignalR `/hubs/submissions`, ghi `notifications.jsonl`), `Submission.RealtimeClient`, `Analytics.Worker`, `requests.http` (ca 1–9).
- `anh/`: Thư mục chứa ảnh chụp màn hình nộp bài (`B1.png`–`B7.png`, `PT1.png`, `PT2a.png`, `PT2b.png`, `PT3.png`, `PT4a.png`, `PT4b.png`).

---

## Phần 4 – Phá thử PT1–PT4

### PT1 – Routing key nhiều cấp (`order.created.v2`) với mẫu `order.*` và `order.#`

- **Dự đoán trước khi chạy:**
  Khi phát sự kiện với routing key `order.created.v2`, subscriber dùng mẫu `order.*` sẽ **không** nhận được vì `*` chỉ khớp đúng một từ sau `order.`, trong khi `order.created.v2` có hai từ sau `order.` (tổng cộng 3 từ). Subscriber dùng `order.#` sẽ **nhận được** vì `#` khớp không hoặc nhiều từ.
- **Ảnh:** `anh/PT1.png`
- **Kết quả thật:**
  - `EventPublisher -- order.created.v2`: phát `EVT-0156-ac4864 key=order.created.v2`.
  - Cửa sổ `order.*`: không in thêm dòng `Nhan` nào.
  - Cửa sổ `order.#` (và `#`): in `Nhan: EVT-0156-ac4864 [order.created.v2] v1.0 - Su kien order.created.v2 #1`.
- **Giải thích vì sao:**
  Trong Topic Exchange của RabbitMQ, routing key được tách thành các từ bởi dấu chấm (`.`). Routing key `order.created.v2` gồm 3 từ (`order`, `created`, `v2`). Ký tự đại diện `*` khớp **đúng 1 từ**, nên `order.*` chỉ khớp các key có 2 từ bắt đầu bằng `order.` (như `order.created`). Ký tự `#` khớp **0 hoặc nhiều từ**, nên `order.#` khớp mọi key bắt đầu bằng `order.` dù có bao nhiêu cấp phía sau.

---

### PT2 – Tắt `Notification.Api`, gửi 2 bài, rồi bật lại `Notification.Api`

- **Dự đoán trước khi chạy:**
  `Grading.Worker` vẫn chấm xong và phát sự kiện bình thường mà không báo lỗi vì worker chỉ publish lên exchange `edusubmit.submission.events` (không gọi trực tiếp `Notification.Api`). Hai sự kiện `submission.graded` sẽ nằm chờ trong hàng đợi bền (`durable: true`) `edusubmit.notifications.submission-graded` với `Ready = 2`, `Consumers = 0`. Khi bật lại `Notification.Api`, dịch vụ sẽ tự động lấy và xử lý đủ cả 2 sự kiện.
- **Ảnh:** `anh/PT2a.png`, `anh/PT2b.png`
- **Kết quả thật:**
  - Khi tắt `Notification.Api` và gửi ca 3 hai lần (`15601`, `15602`): `Grading.Worker` chấm xong cả 2 bài (`score=8`) và phát `submission.graded` bình thường, không có lỗi.
  - Tab Queues trên RabbitMQ: hàng đợi `edusubmit.notifications.submission-graded` có `Ready = 2`, `Consumers = 0`.
  - Khi bật lại `Notification.Api`: nhận và lưu ngay cả hai sự kiện `submission 15601 score=8` và `submission 15602 score=8`, hàng đợi về `Ready = 0`.
- **Giải thích vì sao:**
  Khác với `P4-3` (phát sự kiện khi **chưa từng** có hàng đợi nào bind vào exchange nên sự kiện bị mất hẳn), ở đây `Notification.Api` đã khai báo hàng đợi `edusubmit.notifications.submission-graded` với `durable: true, exclusive: false, autoDelete: false` và đã bind sẵn vào exchange. Khi `Notification.Api` tạm dừng, hàng đợi bền vẫn tồn tại trên RabbitMQ để giữ các bản sao sự kiện mà exchange định tuyến tới; khi dịch vụ bật lại và consume, toàn bộ sự kiện chờ được giao đầy đủ (tách rời vòng đời dịch vụ – temporal decoupling).

---

### PT3 – Sửa sai routing key ở `Grading.Worker` thành `"submission.grade"` (thiếu chữ `d`)

- **Dự đoán trước khi chạy:**
  `Grading.Worker` vẫn chấm bài và publish bình thường không báo lỗi (vì `mandatory: false` và exchange không kiểm tra có hàng đợi khớp hay không). Tuy nhiên `Notification.Api` chỉ bind `submission.graded` nên không nhận được sự kiện; `Submission.RealtimeClient` sẽ chờ hết 15 giây rồi in thông báo quá thời gian.
- **Ảnh:** `anh/PT3.png` (chú ý sửa lại thành `MessagingNames.SubmissionGradedRoutingKey` ngay sau khi thử)
- **Kết quả thật:**
  - `Grading.Worker` vẫn chấm bài và báo đã phát event, không báo lỗi RabbitMQ.
  - `Notification.Api` không nhận được sự kiện nào.
  - `Submission.RealtimeClient` hết 15 giây và in `Qua thoi gian cho thong bao SubmissionGraded.`
- **Giải thích vì sao:**
  RabbitMQ Topic Exchange đối chiếu chính xác routing key theo chuỗi ký tự. `"submission.grade"` không khớp binding `"submission.graded"` của `NotificationQueue`, nên exchange âm thầm bỏ qua tin nhắn (với `mandatory: false`). Đây là lý do thực tế luôn dùng hằng số chung trong project Contracts (`MessagingNames.SubmissionGradedRoutingKey`) thay vì gõ chuỗi thủ công ở nhiều dịch vụ.

---

### PT4 – Chống xử lý trùng lặp với chế độ `-- dup` (có và không có `processedIds`)

- **Dự đoán trước khi chạy:**
  - **Có khối kiểm tra `processedIds.TryAdd(...)` (PT4a):** cùng một `EventId` được gửi 2 lần, subscriber xử lý và in `Nhan` lần 1, còn lần 2 in `Bo qua trung lap: <EventId>` và vẫn gửi `BasicAckAsync`.
  - **Khi comment khối kiểm tra (PT4b):** cùng một `EventId` bị xử lý và in `Nhan` cả 2 lần.
- **Ảnh:** `anh/PT4a.png`, `anh/PT4b.png` (nhớ bỏ comment sau khi chụp)
- **Kết quả thật:**
  - PT4a (có kiểm tra): `Nhan: EVT-0156-b98461 [order.paid] v1.0 - Thanh toan don hang (lan 1)` rồi `Bo qua trung lap: EVT-0156-b98461`.
  - PT4b (comment khối kiểm tra): xử lý lặp lại cùng `EventId` 2 lần liên tiếp.
- **Giải thích vì sao:**
  RabbitMQ đảm bảo giao tin ít nhất một lần (*at-least-once delivery*): nếu mạng chập chờn hoặc consumer sập sau khi xử lý nhưng trước khi kịp `BasicAck`, RabbitMQ sẽ giao lại bản tin đó. Nếu bên nhận không có cơ chế *idempotency* (ghi nhớ `EventId` đã xử lý), một sự kiện như `"đã thanh toán"` xử lý 2 lần có thể dẫn đến trừ tiền 2 lần, giao hàng 2 lần hoặc gửi email/thông báo trùng lặp cho người dùng.

---

## Phần 5 – Bài tập và Câu hỏi mở rộng

- **BT1 (`Analytics.Worker`):** Đã thêm `SubmissionReceivedRoutingKey`, `AnalyticsQueue`, `SubmissionReceivedEvent` trong `EduSubmit.Contracts`; cập nhật `Submission.Api` phát `submission.received` lên `edusubmit.submission.events`; tạo mới `Analytics.Worker` có hàng đợi bền riêng `edusubmit.analytics.submission-events` bind cả `submission.received` và `submission.graded` để thống kê số bài đã nhận / đã chấm mà không sửa `Grading.Worker` hay `Notification.Api`.
- **BT3 (Nhật ký `notifications.jsonl` & câu hỏi `requeue`):**
  - `Notification.Api` ghi mỗi `SubmissionGradedEvent` thành 1 dòng JSON vào `src/Notification.Api/notifications.jsonl` bằng `File.AppendAllTextAsync`; nếu lỗi ghi tệp thì gọi `BasicNackAsync(..., requeue: false)`.
  - **Vì sao không để `requeue: true`?** Nếu lỗi mang tính bền vững (như thiếu quyền ghi đĩa, đường dẫn hỏng, ổ đĩa đầy hoặc dữ liệu lỗi), việc `requeue: true` sẽ đẩy tin nhắn quay lại đầu hàng đợi để consumer lấy lại ngay lập tức và lỗi lại liên tục — tạo ra **vòng lặp vô hạn (poison message loop)** làm nghẽn toàn bộ hệ thống và đốt CPU/log. Dùng `requeue: false` (kết hợp Dead Letter Exchange ở hệ thống thật) giúp cách ly sự cố.
- **Gợi ý mở rộng (`Submission.Api` cập nhật `Processing -> Graded`):**
  Để `Submission.Api` cập nhật trạng thái từ `Processing` sang `Graded` mà **không** để `Grading.Worker` gọi HTTP API của `Submission.Api`, `Submission.Api` cũng đóng vai trò một **subscriber** (tạo thêm một `BackgroundService` khai báo hàng đợi bền riêng của `Submission.Api`, ví dụ `edusubmit.submission-api.submission-graded`, bind vào exchange `edusubmit.submission.events` với routing key `submission.graded`), lắng nghe sự kiện và cập nhật trạng thái trong `SubmissionStore`. Kiến trúc vẫn giữ nguyên tính lỏng lẻo (loose coupling): worker chỉ phát sự kiện, không biết `Submission.Api` cũng đang lắng nghe.
