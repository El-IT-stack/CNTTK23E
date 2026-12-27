# Bài 7 – Event-Driven và Pub/Sub với RabbitMQ

- **Họ và tên:** Vương Quốc Khoa
- **Mã sinh viên:** `dtc245200131`
- **Tên máy chủ RabbitMQ (hostname):** `rmq-dtc245200131` (`rabbit@rmq-dtc245200131`)
- **Dải mã sự kiện (`PubSubDemo`):** `EVT-0131-xxxxxx`
- **Dải mã bài nộp (`EduSubmit 7.3`):** bắt đầu từ `0131 × 100 + 1 = 13101` (`13101`, `13102`, ...)
- **Môi trường chạy thực tế:** .NET 10.0.403 · `RabbitMQ.Client 7.2.2` · `Microsoft.AspNetCore.SignalR.Client 10.0.15` · Docker `rabbitmq:3-management` (RabbitMQ 3.13.7)

---

## 1. Cấu trúc thư mục Bài 7

```text
Bai7/
├── PubSubDemo/                                  # Phần 2: Topic Exchange + 3 Subscriber + Idempotency
│   ├── PubSubDemo.slnx
│   └── src/
│       ├── EventContracts/                      # StudentInfo.cs (dtc245200131), EventContracts.cs
│       ├── EventPublisher/                      # Phát all / dup / v2 / <routingKey> [count]
│       └── EventSubscriber/                     # Hàng đợi riêng + QueueBind theo pattern + chống trùng
├── EventDrivenNotificationSystem/               # Phần 3 + Phần 5 (BT1 & BT3)
│   ├── EventDrivenNotificationSystem.slnx
│   ├── requests.http                            # Đủ 8 ca bắt buộc + Ca 9 SignalR negotiate
│   └── src/
│       ├── EduSubmit.Contracts/                 # StudentInfo.cs (SubmissionIdBase=13100), Messages.cs
│       ├── Submission.Api/                      # Cổng 5200: nhận bài -> 202 + đẩy job + phát submission.received (BT1)
│       ├── Grading.Worker/                      # Nhận job chấm 2s -> phát submission.graded trước khi ACK
│       ├── Notification.Api/                    # Cổng 5300: nhận submission.graded + ghi notifications.jsonl (BT3) + đẩy SignalR
│       ├── Submission.RealtimeClient/           # Nộp bài REST :5200, theo dõi nhóm SignalR :5300
│       └── Analytics.Worker/                    # BT1 (cộng điểm): subscriber thứ 3 đếm submission.received & submission.graded
├── anh/                                         # 15 ảnh chụp thật (B1a/b, B2–B7, PT1, PT2a_terminal/queues, PT2b, PT3, PT4a/b)
└── README.md
```

---

## 2. Giải thích kiến trúc & các câu hỏi cốt lõi

### 2.1. Khác nhau giữa hàng đợi công việc (Bài 6) và Pub/Sub theo sự kiện (Bài 7)
- **Bài 6 (Work Queue):** `Submission.Api` gửi **mệnh lệnh** (*"hãy chấm bài này"*) vào **một hàng đợi dùng chung** (`edusubmit.grading.jobs`) qua default exchange `""`. Nhiều `Grading.Worker` cùng nghe hàng đợi đó sẽ **chia việc** (competing consumers): mỗi bài chỉ đúng 1 worker chấm. Bên gửi biết tên hàng đợi đích.
- **Bài 7 (Event-Driven / Pub-Sub):** Sau khi chấm xong, `Grading.Worker` phát **sự kiện** (*"bài `13101` đã chấm xong, điểm 8"*) lên **Topic Exchange** (`edusubmit.submission.events`) với routing key `submission.graded`. `Grading.Worker` **không biết và không gọi** `Notification.Api` hay `Analytics.Worker`. Mỗi dịch vụ quan tâm tự tạo **hàng đợi bền riêng** (`edusubmit.notifications.submission-graded`, `edusubmit.analytics.submission-events`) và bind vào exchange để nhận **bản sao riêng** của cùng sự kiện.

### 2.2. Quy tắc khớp mẫu `*` và `#` trong Topic Exchange
- Routing key gồm các từ ngăn bởi dấu chấm (`.`), ví dụ `order.created`, `order.created.v2`.
- **`*` (sao):** khớp **đúng một từ**. Do đó `order.*` khớp `order.created`, `order.paid`, `order.shipped` (2 từ), nhưng **không khớp** `order.created.v2` (3 từ).
- **`#` (thăng):** khớp **không hoặc nhiều từ**. Do đó `order.#` khớp cả `order`, `order.created` và `order.created.v2`; còn `#` đứng một mình khớp mọi routing key.

### 2.3. Vì sao phát sự kiện TRƯỚC rồi mới ACK job (`Grading.Worker`), và tại sao bên nhận phải chống trùng (Idempotency)?
- Nếu **ACK trước rồi mới phát sự kiện**, khi worker sập ngay giữa hai bước đó thì job đã bị xóa khỏi hàng đợi công việc mà sự kiện `submission.graded` chưa kịp phát → **mất kết quả vĩnh viễn**.
- Ngược lại, **phát sự kiện trước rồi mới ACK**: nếu sập ở giữa thì RabbitMQ giao lại job (at-least-once), worker chấm lại và phát lại sự kiện. Bên nhận có thể nhận trùng nhưng xử lý trùng được bằng **Idempotency** (lưu `EventId` đã gặp trong `ConcurrentDictionary`, thấy trùng thì bỏ qua nghiệp vụ nhưng **vẫn gọi `BasicAckAsync`** để RabbitMQ xóa tin khỏi hàng đợi).

### 2.4. Vì sao `Submission.Api` vẫn trả `"status": "Processing"` sau khi đã chấm xong (E6-5), và cách mở rộng?
- Trong kiến trúc hướng sự kiện Bài 7, `Grading.Worker` không gọi ngược HTTP/gRPC về `Submission.Api`; kết quả chấm đi theo sự kiện `submission.graded` tới các dịch vụ đăng ký (`Notification.Api`, `Analytics.Worker`).
- **Gợi ý mở rộng (không để worker gọi API):** Để `Submission.Api` tự chuyển trạng thái `Processing → Graded`, chỉ cần gắn thêm một `BackgroundService` trong `Submission.Api` tạo **hàng đợi bền riêng** (ví dụ `edusubmit.submissions.status-updater`) rồi bind vào `edusubmit.submission.events` với routing key `submission.graded`. Khi nhận sự kiện, `Submission.Api` cập nhật `SubmissionStore` mà `Grading.Worker` vẫn giữ nguyên 100% tách rời (loose coupling).

---

## 3. Minh chứng chạy đúng (B1 – B7)

| Ảnh | Nội dung kiểm chứng | Ảnh chụp thực tế |
|---|---|---|
| **B1** | **B1a:** Terminal Antigravity IDE chạy `docker run ... --hostname rmq-dtc245200131` (`Server startup complete`).<br>**B1b:** Trình duyệt RabbitMQ Management trang Overview hiển thị `Cluster rabbit@rmq-dtc245200131` | ![B1a](anh/B1a.png)<br>![B1b](anh/B1b.png) |
| **B2** | `PubSubDemo`: `EventPublisher` phát 5 sự kiện `EVT-0131-...`; `order.*` nhận 3, `user.*` nhận 2, `#` nhận đủ 5 (cùng `EventId` ở các bản sao) | ![B2](anh/B2.png) |
| **B3** | RabbitMQ UI → `Exchanges` → `demo.events` (`topic`, `durable: true`) → bảng **Bindings** đủ 3 dòng `#`, `order.*`, `user.*` kèm `rabbit@rmq-dtc245200131` | ![B3](anh/B3.png) |
| **B4** | `EduSubmit 7.3`: `Submission.Api` (:5200), `Grading.Worker`, `Notification.Api` (:5300) và `Submission.RealtimeClient` nhận SignalR `submission 13101 da cham xong, score=8` | ![B4](anh/B4.png) |
| **B5** | RabbitMQ UI → tab **Connections** hiển thị đồng thời `Grading.Worker-dtc245200131`, `Notification.Api-dtc245200131`, `Analytics.Worker-dtc245200131` và `rabbit@rmq-dtc245200131` | ![B5](anh/B5.png) |
| **B6** | Kiểm thử đủ 8 ca `requests.http` (+ Ca 9 SignalR negotiate), nổi bật Ca 5 `HTTP 200` `{"submissionId":13101,"studentId":"dtc245200131","score":8,"status":"Graded",...}` | ![B6](anh/B6.png) |
| **B7** | **BT1 (cộng điểm):** `Analytics.Worker` nhận đủ `submission.received` và `submission.graded` cho bài `13101` (`Thong ke: da nhan 1 bai, da cham 0 bai` → `da cham 1 bai`), kèm kiểm tra **BT3** tệp `notifications.jsonl` | ![B7](anh/B7.png) |

---

## 4. Bảng phá thử (PT1 – PT4)

| Ca | Thao tác | Dự đoán trước khi chạy | Kết quả thực tế | Giải thích | Ảnh minh chứng |
|---|---|---|---|---|---|
| **PT1** | `PubSubDemo`: bật đồng thời `EventSubscriber` với `"order.*"` và `"order.#"`, sau đó phát `EventPublisher -- order.created.v2` | Chỉ `order.#` nhận được tin; `order.*` không nhận được tin nào vì `order.created.v2` có 3 từ | Publisher phát `EVT-0131-317429 key=order.created.v2` (164 byte). Cửa sổ `order.*` in **0 dòng `Nhan`**; cửa sổ `order.#` nhận **1 dòng** `[dtc245200131] [08:49:20] Nhan: EVT-0131-317429 [order.created.v2] v1.0` | Trong Topic Exchange, `*` chỉ khớp **đúng 1 từ** sau `order.` nên không khớp 2 từ `created.v2`; còn `#` khớp **0 hoặc nhiều từ** nên khớp hoàn toàn khóa 3 cấp `order.created.v2`. | ![PT1](anh/PT1.png) |
| **PT2** | `EduSubmit 7.3`: tắt `Notification.Api`, gửi Ca 3 (`POST /api/submissions`) 2 lần (`13103`, `13104`), kiểm tra tab **Queues** và log `Grading.Worker`; sau đó bật lại `Notification.Api` | `Grading.Worker` vẫn chấm bình thường không lỗi; 2 sự kiện nằm chờ (`Ready = 2`, `Consumers = 0`) trong hàng đợi bền `edusubmit.notifications.submission-graded`; bật lại `Notification.Api` sẽ nhận ngay cả 2 tin (`Ready → 0`) | **PT2a:** `POST 1 → 202 (13103)`, `POST 2 → 202 (13104)`. `Grading.Worker` chấm cả 2 bài không báo lỗi; tab **Queues** báo `edusubmit.notifications.submission-graded` có **`Ready = 2`, `Unacked = 0`, `Consumers = 0`**, `durable = true`.<br>**PT2b:** Bật lại `Notification.Api`, dịch vụ nhận ngay 2 sự kiện `13103` và `13104` (`score=8`), hàng đợi về **`Ready = 0`, `Consumers = 1`**. | Nhờ hàng đợi của `Notification.Api` khai báo `durable: true, exclusive: false, autoDelete: false` và đã bind sẵn vào exchange, RabbitMQ tiếp tục chép và giữ an toàn sự kiện ngay cả khi `Notification.Api` tắt (khác P4-3 khi chưa từng có hàng đợi nào bind thì sự kiện bị bỏ mất). | ![PT2a_terminal](anh/PT2a_terminal.png)<br>![PT2a_queues](anh/PT2a_queues.png)<br>![PT2b](anh/PT2b.png) |
| **PT3** | Sửa tạm `Grading.Worker/Program.cs` đổi `routingKey` thành `"submission.grade"` (thiếu chữ `d`), build và chạy lại worker + `Submission.RealtimeClient` | `Grading.Worker` vẫn publish không báo lỗi; nhưng exchange không tìm thấy binding nào khớp `"submission.grade"` nên bỏ tin → `Submission.RealtimeClient` chờ hết 15 giây rồi báo quá thời gian | `Grading.Worker` in `[08:51:03] Da cham submission 13105: score=8. Da phat event submission.graded.` (không hề báo lỗi!). `Submission.RealtimeClient` nộp bài `13105`, chờ đủ 15 giây rồi in **`[dtc245200131] Qua thoi gian cho thong bao SubmissionGraded.`** *(Đã sửa lại đúng hằng `MessagingNames.SubmissionGradedRoutingKey` ngay sau khi chụp).* | Khi publish với `mandatory: false`, RabbitMQ âm thầm bỏ qua tin không khớp binding nào mà không báo lỗi cho publisher. Đây là lý do bắt buộc dùng hằng số chung trong `EduSubmit.Contracts` thay vì gõ tay chuỗi routing key. | ![PT3](anh/PT3.png) |
| **PT4** | `PubSubDemo`: bật `order.*`, chạy `EventPublisher -- dup` (phát 2 lần cùng `EventId`). Sau đó comment khối `if (!processedIds.TryAdd(...))` trong `EventSubscriber`, chạy lại và phát `-- dup` lần nữa | **PT4a (có chống trùng):** chỉ in `Nhan` lần 1, lần 2 in `Bo qua trung lap` rồi ACK.<br>**PT4b (đã comment):** in `Nhan` cả 2 lần với cùng một `EventId`. | **PT4a:** Publisher phát 2 lần `EVT-0131-0a46b0`. Subscriber in `Nhan: EVT-0131-0a46b0 ... (lan 1)` và **`Bo qua trung lap: EVT-0131-0a46b0`**.<br>**PT4b:** Publisher phát 2 lần `EVT-0131-ab1f12`. Subscriber xử lý **2 lần liên tiếp cùng `EVT-0131-ab1f12`**: `(lan 1)` và `(lan 2 - TRUNG)` *(Đã mở lại comment ngay sau khi chụp).* | Giao thức AMQP/RabbitMQ đảm bảo *at-least-once* nên tin có thể bị giao lặp. Trong hệ thống thật, nếu xử lý 2 lần sự kiện `order.paid` (đã thanh toán) mà không có idempotency sẽ gây hậu quả nghiêm trọng như trừ tiền/xuất kho/tạo hóa đơn hai lần cho cùng một đơn hàng. | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |

---

## 5. Phần 5 – Bài tập mở rộng (BT1 & BT3)

### BT1 (Cộng điểm) – `Analytics.Worker` (Subscriber thứ 3)
- Bổ sung vào `EduSubmit.Contracts/Messages.cs`: hằng `SubmissionReceivedRoutingKey = "submission.received"`, `AnalyticsQueue = "edusubmit.analytics.submission-events"`, và record `SubmissionReceivedEvent`.
- `Submission.Api` phát thêm `SubmissionReceivedEvent` lên cùng exchange `edusubmit.submission.events` sau khi đẩy job chấm bài (không biết ai nhận).
- `Analytics.Worker` (`ClientProvidedName = "Analytics.Worker-dtc245200131"`) tự khai báo hàng đợi bền riêng `edusubmit.analytics.submission-events`, bind cả `submission.received` và `submission.graded`, đếm trực tiếp mà **không sửa bất kỳ dòng nào** của `Grading.Worker` và `Notification.Api`. Kết quả thật xem tại ảnh **B7**.

### BT3 – Ghi nhật ký thông báo `notifications.jsonl` trong `Notification.Api`
- Trong `RabbitMqGradedEventSubscriber`, mỗi sự kiện `SubmissionGradedEvent` nhận được đều được ghi thêm một dòng JSON vào tệp `notifications.jsonl` bằng `File.AppendAllTextAsync`. Nếu ghi tệp lỗi, dịch vụ ghi log lỗi và gọi `BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false)`.
- **Trả lời câu hỏi BT3 – Vì sao không để `requeue: true` khi ghi tệp lỗi?**
  - Nếu lỗi ghi tệp là lỗi dai dẳng (đĩa đầy, thiếu quyền ghi, đường dẫn sai), đặt `requeue: true` sẽ đẩy ngay thông điệp về đầu hàng đợi rồi RabbitMQ giao lại liên tục hàng nghìn lần/giây (vòng lặp vô hạn / poison-message loop), làm nghẽn CPU, đầy log và chặn các thông điệp hợp lệ phía sau. Dùng `requeue: false` (kết hợp Dead-Letter Exchange trong hệ thống thật) giúp cách ly sự cố an toàn.

---

## 6. Hướng dẫn chạy nhanh toàn bộ Bài 7

```powershell
# 1. Bật RabbitMQ mang MSSV dtc245200131 (cổng 5672 và 15672 - guest/guest)
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200131 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management

# 2. Chạy Phần 2 - PubSubDemo (4 terminal tại F:\Code_demo\Bai7\PubSubDemo)
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
dotnet run --project src/EventPublisher

# 3. Chạy Phần 3 + BT1 - EduSubmit 7.3 (5 terminal tại F:\Code_demo\Bai7\EventDrivenNotificationSystem)
dotnet run --project src/Submission.Api              # cổng 5200
dotnet run --project src/Notification.Api            # cổng 5300
dotnet run --project src/Grading.Worker
dotnet run --project src/Analytics.Worker            # BT1 cộng điểm
dotnet run --project src/Submission.RealtimeClient
```
