# Bài 7 – Event-Driven Architecture & Pub/Sub với RabbitMQ

- **Sinh viên:** Hà Đức Minh
- **MSSV:** `dtc245200002`
- **4 số cuối MSSV:** `0002` (mã bài nộp bắt đầu từ `201`, tiền tố sự kiện `EVT-0002-...`, hostname RabbitMQ `rmq-dtc245200002`)

## Cấu trúc thư mục

```text
Bai7/
├── PubSubDemo/                       # Phần 2: Pub/Sub với Topic Exchange (demo.events)
│   ├── PubSubDemo.slnx
│   └── src/
│       ├── EventContracts/           # StudentInfo, EventNames, RoutingKeys, DemoEvent
│       ├── EventPublisher/           # Phát 5 sự kiện, dup, v2, routing key tùy chọn
│       └── EventSubscriber/          # Hàng đợi riêng + bind (*, #) + chống xử lý trùng
├── EventDrivenNotificationSystem/    # Phần 3 + Phần 5: EduSubmit 7.3
│   ├── EventDrivenNotificationSystem.slnx
│   ├── requests.http                 # 9 ca kiểm thử REST & SignalR negotiate
│   └── src/
│       ├── EduSubmit.Contracts/      # StudentInfo, Messages, MessagingNames
│       ├── Submission.Api/           # Cổng 5200: nhận bài -> trả 202, đẩy job & phát submission.received
│       ├── Grading.Worker/           # Nhận job, chấm điểm, phát sự kiện submission.graded
│       ├── Notification.Api/         # Cổng 5300: nghe sự kiện, lưu RAM, ghi notifications.jsonl (BT3), đẩy SignalR
│       ├── Submission.RealtimeClient/# Console client: nộp bài qua REST, nhận kết quả qua SignalR
│       └── Analytics.Worker/         # BT1: dịch vụ thứ 3 đếm số bài đã nhận & đã chấm
├── anh/                              # Thư mục lưu ảnh chụp minh chứng (B1–B7, PT1–PT4b)
└── README.md
```

---

## Phần 4 – Phá thử PT1–PT4

### PT1 – Routing key 3 cấp (`order.created.v2`) với `order.*` và `order.#`
- **Dự đoán trước khi chạy:** Chỉ cửa sổ `order.#` nhận được sự kiện `order.created.v2`; cửa sổ `order.*` không nhận được.
- **Kết quả thực tế:** `order.#` in dòng `Nhan: EVT-0002-... [order.created.v2]`; `order.*` không in gì.
- **Giải thích:** Routing key `order.created.v2` gồm **3 từ** ngăn bởi dấu chấm. Theo quy tắc topic exchange của RabbitMQ, `*` chỉ khớp **đúng 1 từ** sau `order.` (nên `order.*` chỉ khớp 2 từ như `order.created`), còn `#` khớp **0 hoặc nhiều từ** (nên `order.#` khớp cả `order.created` lẫn `order.created.v2`).

### PT2 – Tắt `Notification.Api` khi gửi bài (hàng đợi bền `durable: true`)
- **Dự đoán trước khi chạy:** `Grading.Worker` vẫn chấm và phát sự kiện bình thường không báo lỗi. Hai sự kiện `submission.graded` nằm chờ trong hàng đợi `edusubmit.notifications.submission-graded` (`Ready: 2, Consumers: 0`). Khi bật lại `Notification.Api`, dịch vụ tự nhận ngay cả 2 sự kiện còn chờ.
- **Kết quả thực tế:** Đúng như dự đoán. Worker không lỗi vì chỉ phát lên exchange; hàng đợi bền giữ lại 2 tin khi `Notification.Api` tắt và giao ngay khi bật lại.
- **Giải thích:** Khác với `PubSubDemo` (dùng hàng đợi tạm `exclusive: true, autoDelete: true`, tắt là mất) và khác với P4-3 (phát khi chưa có hàng đợi nào bind thì tin mất hẳn), ở đây `Notification.Api` dùng hàng đợi bền (`durable: true, autoDelete: false`) đã bind sẵn từ trước nên RabbitMQ lưu giữ bản sao sự kiện cho tới khi consumer hoạt động lại.

### PT3 – Sai routing key ở `Grading.Worker` (`"submission.grade"` thiếu chữ `d`)
- **Dự đoán trước khi chạy:** `Grading.Worker` vẫn chấm xong và phát sự kiện không báo lỗi, nhưng `Notification.Api` không nhận được và `Submission.RealtimeClient` bị hết giờ chờ 15 giây (`Qua thoi gian cho thong bao SubmissionGraded.`).
- **Kết quả thực tế:** Worker in `Da cham submission ... Da phat event submission.graded.` bình thường vì `mandatory: false` và RabbitMQ không kiểm tra nội dung routing key; nhưng không có hàng đợi nào bind với `submission.grade` nên tin bị bỏ, máy khách timeout sau 15 giây.
- **Giải thích:** Topic exchange so khớp chính xác chuỗi routing key theo mẫu bind. Chỉ sai 1 ký tự (`submission.grade` vs `submission.graded`) là tin không tới được hàng đợi đích. Đây là lý do thực tế luôn phải dùng hằng số dùng chung trong `EduSubmit.Contracts` (`MessagingNames.SubmissionGradedRoutingKey`) thay vì gõ chuỗi thủ công.

### PT4 – Chống xử lý trùng (Idempotency) với `-- dup`
- **Dự đoán trước khi chạy:**
  - Khi **có** khối `if (!processedIds.TryAdd(...))`: sự kiện lần 1 được xử lý (`Nhan: EVT-...`), sự kiện lần 2 cùng `EventId` bị bỏ qua (`Bo qua trung lap: EVT-...`) nhưng vẫn được `BasicAckAsync`.
  - Khi **comment** khối kiểm tra trùng: cả 2 lần đều in `Nhan: EVT-...` với cùng một `EventId`.
- **Kết quả thực tế:** Đúng như dự đoán: có kiểm tra thì xử lý 1 lần; bỏ kiểm tra thì cùng 1 `EventId` bị xử lý 2 lần.
- **Giải thích:** RabbitMQ đảm bảo giao tin **ít nhất một lần (at-least-once)**, nên một sự kiện có thể bị giao lặp khi mạng chập chờn hoặc worker sập trước khi ack. Trong hệ thống thật, nếu xử lý 2 lần sự kiện *"đã thanh toán"* (`order.paid`) mà không chống trùng, hệ thống có thể trừ tiền/cộng điểm 2 lần hoặc tạo 2 đơn giao hàng. Lưu ý khi phát hiện trùng vẫn phải gọi `BasicAckAsync` để RabbitMQ xóa tin khỏi hàng đợi.

---

## Phần 5 – Bài tập

### BT1 – `Analytics.Worker` (dịch vụ thứ ba đếm bài đã nhận & đã chấm)
- Đã thêm vào `EduSubmit.Contracts/Messages.cs`:
  - Hằng `SubmissionReceivedRoutingKey = "submission.received"`
  - Hằng `AnalyticsQueue = "edusubmit.analytics.submission-events"`
  - Record `SubmissionReceivedEvent(int SubmissionId, int AssignmentId, string StudentId, DateTimeOffset ReceivedAt)`
- Đã cập nhật `Submission.Api`: sau khi đẩy job vào `edusubmit.grading.jobs`, phát thêm sự kiện `submission.received` lên exchange `edusubmit.submission.events` (không sửa `Grading.Worker` và `Notification.Api`).
- Đã tạo project `src/Analytics.Worker` trong solution `EventDrivenNotificationSystem`: khai báo exchange, tạo hàng đợi bền riêng `edusubmit.analytics.submission-events`, bind cả `submission.received` và `submission.graded`, đếm theo `eventArgs.RoutingKey` và in thống kê.

### BT3 – Ghi nhật ký thông báo `notifications.jsonl`
- Đã cập nhật `Notification.Api/Program.cs`: trong `RabbitMqGradedEventSubscriber`, mỗi khi nhận `SubmissionGradedEvent` sẽ tuần tự hóa thành một dòng JSON và ghi nối vào tệp `notifications.jsonl` bằng `File.AppendAllTextAsync` (có `SemaphoreSlim` bảo vệ khi ghi đồng thời).
- Nếu ghi tệp gặp lỗi, gọi `BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false)` và thoát sớm.
- **Vì sao không để `requeue: true`?**
  Nếu để `requeue: true`, tin nhắn bị trả lại đầu hàng đợi và RabbitMQ sẽ giao lại **ngay lập tức** cho chính `Notification.Api`. Nếu nguyên nhân lỗi là vĩnh viễn hoặc đang kéo dài (ví dụ: hết dung lượng đĩa, thiếu quyền ghi tệp, đường dẫn không hợp lệ), tin nhắn sẽ rơi vào vòng lặp vô tận: *nhận -> lỗi ghi -> requeue -> nhận lại -> lỗi ghi* (poison message loop), làm nghẽn toàn bộ consumer và tốn CPU/IO vô ích. Dùng `requeue: false` (kết hợp Dead Letter Exchange trong hệ thống thật) giúp tách riêng tin lỗi mà không làm tắc luồng xử lý.

### Thảo luận mở rộng (E6-5): Làm thế nào để `Submission.Api` đổi trạng thái `Processing -> Graded` mà không để worker gọi API?
- `Submission.Api` đóng thêm vai trò **Subscriber** (tương tự `Notification.Api`): chạy một `BackgroundService` kết nối RabbitMQ, khai báo một **hàng đợi bền riêng** (ví dụ `edusubmit.submission-api.submission-graded`) và bind vào exchange `edusubmit.submission.events` với routing key `submission.graded`.
- Khi `Grading.Worker` chấm xong và phát sự kiện `submission.graded`, exchange sẽ chép bản sao sự kiện đến cả `Notification.Api` lẫn `Submission.Api`. `Submission.Api` nhận sự kiện và tự cập nhật trạng thái trong `SubmissionStore` (hoặc CSDL của nó) từ `Processing` sang `Graded`. Nhờ đó `Grading.Worker` hoàn toàn không cần biết hay gọi HTTP tới `Submission.Api`.

---

## Danh sách ảnh minh chứng (`anh/`)

| Ảnh | Nội dung |
|---|---|
| `anh/B1.png` | Khởi chạy RabbitMQ với `--hostname rmq-dtc245200002` và trang Overview `rabbit@rmq-dtc245200002` |
| `anh/B2.png` | 4 cửa sổ `PubSubDemo`: `order.*` (3 tin), `user.*` (2 tin), `#` (5 tin), `EventPublisher` |
| `anh/B3.png` | Tab Exchanges -> `demo.events` -> Bindings 3 dòng (`order.*`, `user.*`, `#`) |
| `anh/B4.png` | 4 cửa sổ `EduSubmit 7.3`: `Submission.Api`, `Notification.Api`, `Grading.Worker`, `Submission.RealtimeClient` nhận SignalR `submission 201 da cham xong, score=8` |
| `anh/B5.png` | Tab Connections hiển thị `Grading.Worker-dtc245200002`, `Notification.Api-dtc245200002`, `Analytics.Worker-dtc245200002` |
| `anh/B6.png` | Kiểm thử `requests.http` ca 5 trả về `200 OK` (`"status": "Graded"`, `submissionId: 201`) |
| `anh/B7.png` | **BT1**: Cửa sổ `Analytics.Worker` nhận đủ `submission.received` & `submission.graded` và in thống kê |
| `anh/PT1.png` | Phá thử PT1: `order.created.v2` chỉ khớp `order.#`, không khớp `order.*` |
| `anh/PT2a.png` | Phá thử PT2a: tắt `Notification.Api`, hàng đợi bền giữ `Ready: 2, Consumers: 0` |
| `anh/PT2b.png` | Phá thử PT2b: bật lại `Notification.Api`, nhận ngay 2 sự kiện đang chờ |
| `anh/PT3.png` | Phá thử PT3: sửa tạm routing key `"submission.grade"` -> máy khách timeout 15 giây |
| `anh/PT4a.png` | Phá thử PT4a: `-- dup` khi **có** kiểm tra trùng -> `Bo qua trung lap` |
| `anh/PT4b.png` | Phá thử PT4b: `-- dup` khi **comment** kiểm tra trùng -> xử lý 2 lần cùng `EventId` |

> **Lưu ý:** Cần bật **Docker Desktop** trước khi chạy lại RabbitMQ.

1. **Bật RabbitMQ (Terminal riêng):**
   ```powershell
   docker rm -f edusubmit-rabbitmq
   docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200002 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
   ```
   - Chụp **`anh/B1.png`**: Terminal chạy lệnh trên + trình duyệt `http://localhost:15672` (`guest`/`guest`) thấy `rabbit@rmq-dtc245200002`.

2. **Chạy `PubSubDemo` (trong thư mục `Bai7/PubSubDemo`):**
   - Mở 4 terminal:
     - `dotnet run --project src/EventSubscriber -- "order.*"`
     - `dotnet run --project src/EventSubscriber -- "user.*"`
     - `dotnet run --project src/EventSubscriber -- "#"`
     - `dotnet run --project src/EventPublisher`
   - Chụp **`anh/B2.png`** (4 cửa sổ terminal) & **`anh/B3.png`** (tab Exchanges -> `demo.events` -> Bindings 3 dòng).
   - Thực hiện phá thử PT1 (`order.#` + `-- order.created.v2`) và PT4 (`-- dup` có/không comment) để chụp **`anh/PT1.png`**, **`anh/PT4a.png`**, **`anh/PT4b.png`**.

3. **Chạy `EventDrivenNotificationSystem` (trong thư mục `Bai7/EventDrivenNotificationSystem`):**
   - Mở các terminal theo thứ tự:
     - `dotnet run --project src/Submission.Api`
     - `dotnet run --project src/Notification.Api`
     - `dotnet run --project src/Grading.Worker`
     - `dotnet run --project src/Analytics.Worker`
     - `dotnet run --project src/Submission.RealtimeClient`
   - Chụp **`anh/B4.png`** (4 cửa sổ kết quả SignalR), **`anh/B5.png`** (tab Connections), **`anh/B6.png`** (`requests.http` ca 5 trả về `200 Graded`), **`anh/B7.png`** (cửa sổ `Analytics.Worker` có `submission.received` và `submission.graded`).
   - Thực hiện phá thử PT2 (tắt/bật `Notification.Api`) và PT3 (sửa tạm `"submission.grade"`) để chụp **`anh/PT2a.png`**, **`anh/PT2b.png`**, **`anh/PT3.png`**.
