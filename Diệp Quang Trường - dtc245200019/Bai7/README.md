# Bài 7: Kiến trúc hướng sự kiện (Event-Driven) và Pub/Sub với RabbitMQ

- **Sinh viên:** Diệp Quang Trường — **MSSV:** `dtc245200019`
- **Mã bài nộp / tiền tố sự kiện:** `1901`, `1902`, ... (`0019 × 100 + 1`) và `EVT-0019-<6 ký tự>`
- **Môi trường kiểm chứng:** `.NET 11 SDK` (`11.0.101`) + **RabbitMQ `4.4.2` / Erlang `28.5.0.10`** (`localhost:5672`, Management UI `http://localhost:15672`). *(Lưu ý: máy Windows chạy RabbitMQ portable trực tiếp thay cho Docker Desktop nên Management UI hiển thị node `rabbit@DESKTOP-EF8GM7D`).*

---

## 1. Cấu trúc thư mục

```text
Bai7/
├── .gitignore                                           # Loại trừ bin/, obj/, .vs/, notifications.jsonl
├── PubSubDemo/                                          # Phần 2: Một bên phát, nhiều bên nhận (Topic Exchange)
│   ├── PubSubDemo.slnx
│   ├── .gitignore
│   └── src/
│       ├── EventContracts/
│       │   ├── StudentInfo.cs                           # MSSV = "dtc245200019", Last4 = "0019"
│       │   └── EventContracts.cs                        # Exchange "demo.events", 5 RoutingKeys, DemoEvent
│       ├── EventPublisher/Program.cs                    # Phát all | dup | v2 | <routingKey> [count]
│       └── EventSubscriber/Program.cs                   # Queue riêng exclusive, bind pattern + chống trùng TryAdd
│
├── EventDrivenNotificationSystem/                       # Phần 3 + Phần 5 (BT1, BT3): EduSubmit 7.3
│   ├── EventDrivenNotificationSystem.slnx
│   ├── .gitignore
│   ├── requests.http                                    # 9 kịch bản REST + SignalR negotiate
│   └── src/
│       ├── EduSubmit.Contracts/
│       │   ├── StudentInfo.cs                           # SubmissionIdBase = 1900 (1901, 1902, ...)
│       │   └── Messages.cs                              # GradingQueue, SubmissionEventsExchange, SubmissionGradedEvent, BT1
│       ├── Submission.Api/                              # Cổng 5200: nhận bài -> đẩy job + phát submission.received -> 202
│       ├── Grading.Worker/                              # Nhận job -> chấm 2s -> phát submission.graded trước -> BasicAck
│       ├── Notification.Api/                            # Cổng 5300: BackgroundService nghe sự kiện + ghi BT3 + SignalR Hub
│       ├── Submission.RealtimeClient/                   # Kết nối SignalR (:5300), nộp bài (:5200), chờ thông báo nhóm
│       └── Analytics.Worker/                            # BT1: subscriber thứ 3 đếm submission.received & submission.graded
│
├── anh/                                                 # 13 ảnh minh chứng chạy thật (tất cả < 150 KB)
│   ├── B1.png                                           # RabbitMQ Overview (:15672) & rabbitmqctl
│   ├── B2.png                                           # PubSubDemo 4 cửa sổ: order.* (3), user.* (2), # (5), Publisher
│   ├── B3.png                                           # Exchange demo.events & 3 dòng Bindings trên :15672
│   ├── B4.png                                           # EduSubmit 7.3 End-to-End 4 cửa sổ (1901 -> SignalR score=8)
│   ├── B5.png                                           # Tab Connections trên :15672 (mang MSSV dtc245200019)
│   ├── B6.png                                           # Kết quả chạy 9 ca requests.http (Ca 5: 200 Graded)
│   ├── B7.png                                           # BT1 Analytics.Worker (1/0 -> 2/2) & BT3 notifications.jsonl
│   ├── PT1.png, PT2a.png, PT2b.png, PT3.png, PT4a.png, PT4b.png
└── README.md
```

---

## 2. Hướng dẫn chạy nhanh

### 2.1. Chạy `PubSubDemo` (Phần 2)
```powershell
cd d:\PTUDPT\code_demo\Bai7\PubSubDemo
dotnet build PubSubDemo.slnx
# Mở 3 terminal chạy 3 subscriber:
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
# Terminal 4 phát sự kiện:
dotnet run --project src/EventPublisher
```

### 2.2. Chạy `EventDrivenNotificationSystem` (Phần 3 + BT1 + BT3)
```powershell
cd d:\PTUDPT\code_demo\Bai7\EventDrivenNotificationSystem
dotnet build EventDrivenNotificationSystem.slnx
# Mở các terminal chạy song song:
dotnet run --project src/Submission.Api --launch-profile http
dotnet run --project src/Notification.Api --launch-profile http
dotnet run --project src/Grading.Worker
dotnet run --project src/Analytics.Worker
dotnet run --project src/Submission.RealtimeClient
```

---

## 3. Ảnh minh chứng các bước thực hành (`B1` – `B7`)

### `B1` — Kiểm tra RabbitMQ & môi trường
![B1 - RabbitMQ Overview](anh/B1.png)

### `B2` & `B3` — `PubSubDemo`: 1 Publisher phát 5 sự kiện → 3 Subscriber (`3 / 2 / 5`) & Bindings trên `demo.events`
- `EventPublisher` phát 5 sự kiện (`order.created`, `order.paid`, `order.shipped`, `user.registered`, `user.updated`) lên topic exchange `demo.events`.
- Subscriber `order.*` nhận đúng **3** sự kiện, `user.*` nhận **2**, và `#` nhận đủ **5** bản sao (khác với Bài 6 là các worker chia nhau từ 1 hàng đợi).

![B2 - PubSubDemo 4 cua so](anh/B2.png)
![B3 - Exchange demo.events va 3 Bindings](anh/B3.png)

### `B4` & `B5` — `EduSubmit 7.3` End-to-End (REST → RabbitMQ → Worker → Event → SignalR) & Connections
- `Submission.RealtimeClient` kết nối SignalR tới `Notification.Api` (`:5300`), nộp bài qua `POST http://127.0.0.1:5200/api/submissions` nhận `202 Accepted` (`submissionId = 1901`), tham gia nhóm `submission:1901`.
- Sau 2 giây, `Grading.Worker` chấm xong (`score = 8`), phát `submission.graded` lên exchange `edusubmit.submission.events`; `Notification.Api` nhận từ hàng đợi bền `edusubmit.notifications.submission-graded` và đẩy SignalR `SubmissionGraded` về đúng máy khách.

![B4 - EduSubmit 7.3 End-to-End](anh/B4.png)
![B5 - RabbitMQ Connections mang MSSV](anh/B5.png)

### `B6` — Kiểm thử 9 ca trong `requests.http`
![B6 - Ket qua 9 ca requests.http](anh/B6.png)

---

## 4. Phá thử `PT1` – `PT4` (Dự đoán, Kết quả thật & Giải thích)

| Ca | Thao tác phá thử | Dự đoán trước khi chạy | Kết quả thật quan sát được | Giải thích | Ảnh minh chứng |
| --- | --- | --- | --- | --- | --- |
| **PT1** | `PubSubDemo`: bật đồng thời `order.*` và `order.#`, rồi chạy `EventPublisher -- order.created.v2` | `order.created.v2` có 3 từ nên `order.*` không khớp, chỉ `order.#` nhận được tin. | `order.*` nhận **0** tin; `order.#` in `[dtc245200019] Nhan: EVT-0019-4e0b54 [order.created.v2]`. | Dấu `*` chỉ khớp **đúng 1 từ** sau `order.`, còn `#` khớp **0 hoặc nhiều từ** nên khớp được `order.created.v2` (3 từ). | ![PT1](anh/PT1.png) |
| **PT2** | `EduSubmit`: tắt `Notification.Api`, gửi ca 3 hai lần (`1903`, `1904`), xem tab Queues (`PT2a`), sau đó bật lại `Notification.Api` (`PT2b`) | `Grading.Worker` vẫn chấm bình thường; 2 sự kiện nằm chờ trong hàng đợi bền `edusubmit.notifications.submission-graded` (`Ready = 2`); bật lại sẽ nhận hết và về `Ready = 0`. | `PT2a`: `edusubmit.notifications.submission-graded` có **`Ready = 2, Consumers = 0`**; `PT2b`: khi bật lại, `Notification.Api` nhận ngay cả 2 sự kiện và hàng đợi về **`Ready = 0, Consumers = 1`**. | Hàng đợi của `Notification.Api` khai báo `durable: true, autoDelete: false` nên RabbitMQ giữ sự kiện khi dịch vụ tạm ngừng (khác với P4-3 lúc chưa có hàng đợi nào bind vào exchange). | ![PT2a](anh/PT2a.png)<br>![PT2b](anh/PT2b.png) |
| **PT3** | `Grading.Worker`: đặt routing key thành `"submission.grade"` (thiếu chữ `d`), chạy lại worker và `Submission.RealtimeClient` | Worker vẫn chấm và phát không báo lỗi, nhưng không khớp binding `"submission.graded"` nên sự kiện bị rơi, máy khách chờ 15s rồi báo hết giờ. | Worker chấm xong `1905` và in `Da phat event submission.grade.` (không lỗi); `Submission.RealtimeClient` chờ đủ 15 giây rồi in **`Qua thoi gian cho thong bao SubmissionGraded.`**. | RabbitMQ topic exchange với `mandatory: false` sẽ âm thầm bỏ qua tin không khớp bất kỳ binding nào; lỗi gõ sai routing key không gây exception tại bên phát. | ![PT3](anh/PT3.png) |
| **PT4** | `PubSubDemo`: bật `order.*`, chạy `EventPublisher -- dup` khi có khối `TryAdd` (`PT4a`) và khi bỏ qua chống trùng `--no-dedup` (`PT4b`) | Có `TryAdd`: lần 1 `Nhan`, lần 2 `Bo qua trung lap`. Không có `TryAdd`: cả 2 lần đều `Nhan` cùng `EventId`. | `PT4a`: lần 1 `Nhan: EVT-0019-bfb9be`, lần 2 **`Bo qua trung lap: EVT-0019-bfb9be`**. `PT4b`: cả 2 lần đều in **`Nhan: EVT-0019-798842`** (`lan 1` và `lan 2 - TRUNG`). | RabbitMQ giao tin theo cơ chế *at-least-once*; nếu thiếu kiểm tra idempotency theo `EventId`, hệ thống thật sẽ xử lý trùng (ví dụ trừ tiền/thanh toán 2 lần cho cùng một đơn hàng). | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |

---

## 5. Bài tập mở rộng (Phần 5: `BT1`, `BT3`)

- **BT1 (`Analytics.Worker` — ảnh `B7.png`):**
  - Thêm dịch vụ thứ 3 `Analytics.Worker` lắng nghe hàng đợi bền riêng `edusubmit.analytics.submission-events` bind cả `submission.received` (do `Submission.Api` phát) và `submission.graded` (do `Grading.Worker` phát) mà **không cần sửa `Grading.Worker` hay `Notification.Api`**.
  - Kết quả chạy thật: đếm chính xác từ `da nhan 1 bai, da cham 0 bai` → `da nhan 1 bai, da cham 1 bai` → `da nhan 2 bai, da cham 1 bai` → `da nhan 2 bai, da cham 2 bai`.
- **BT3 (Ghi nhật ký `notifications.jsonl`):**
  - `Notification.Api` ghi nối từng sự kiện nhận được thành một dòng JSON vào `notifications.jsonl` trước khi `BasicAckAsync`; nếu ghi tệp lỗi thì `BasicNackAsync(..., requeue: false)` (không `requeue: true` để tránh vòng lặp vô hạn khi lỗi đĩa/quyền ghi lặp lại liên tục).

![B7 - Analytics.Worker BT1 va notifications.jsonl BT3](anh/B7.png)
