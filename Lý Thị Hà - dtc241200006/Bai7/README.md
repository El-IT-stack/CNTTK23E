# Bài 7: Kiến trúc hướng sự kiện và Pub/Sub với RabbitMQ

- **Họ và tên:** Lý Thị Hà
- **MSSV:** `dtc241200006`
- **Lớp:** CNTT K23E – Học phần *Phát triển ứng dụng phân tán* (ICTU)
- **Định danh sinh viên trong bài:**
  - 4 chữ số cuối MSSV: `0006`
  - Mẫu `EventId` (Phần 2): `EVT-0006-<6 ký tự hex>`
  - `SubmissionIdBase` (Phần 3): `int.Parse("0006") * 100 = 600` → Mã bài nộp bắt đầu từ **`601, 602, 603, ...`**
  - Hostname RabbitMQ: `rmq-dtc241200006` (hiển thị `rabbit@rmq-dtc241200006` trên RabbitMQ Management UI)
  - `ClientProvidedName`: `EventPublisher-dtc241200006`, `EventSubscriber-<pattern>-dtc241200006`, `Submission.Api-dtc241200006`, `Grading.Worker-dtc241200006`, `Notification.Api-dtc241200006`, `Analytics.Worker-dtc241200006`

---

## 1. Cấu trúc thư mục `Bai7/`

```text
Bai7/
├── .gitignore
├── README.md
├── anh/                                        # 16 ảnh minh chứng B1..B7, PT1..PT4 (tất cả PNG ≤ 1 MB)
├── PubSubDemo/                                 # Phần 2: Demo Pub/Sub Topic Exchange + Idempotency + Versioning
│   ├── .gitignore
│   ├── PubSubDemo.slnx
│   └── src/
│       ├── EventContracts/                     # StudentInfo.cs, EventContracts.cs (DemoEvent, EventNames, RoutingKeys)
│       ├── EventPublisher/                     # CLI phát sự kiện: all | dup | v2 | <routingKey> [count]
│       └── EventSubscriber/                    # Subscriber theo wildcard (*, #), chống trùng lặp bằng ConcurrentDictionary
└── EventDrivenNotificationSystem/              # Phần 3 + Phần 5 (BT1 & BT3): EduSubmit 7.3 Event-Driven + SignalR
    ├── .gitignore
    ├── EventDrivenNotificationSystem.slnx
    ├── requests.http                           # Bộ 9 ca kiểm thử HTTP + SignalR negotiate (@id = 601)
    └── src/
        ├── EduSubmit.Contracts/                # StudentInfo (Base=600), MessagingNames, các DTO/Event record
        ├── Submission.Api/                     # Port 5200: nhận bài (202), đẩy job + phát submission.received (BT1)
        ├── Grading.Worker/                     # Chấm bài (2s), phát submission.graded TRƯỚC khi ACK job
        ├── Notification.Api/                   # Port 5300: nhận submission.graded, ghi notifications.jsonl (BT3), đẩy SignalR
        ├── Submission.RealtimeClient/          # Kết nối SignalR Hub, nộp bài, WatchSubmission(id), nhận kết quả realtime
        └── Analytics.Worker/                   # (BT1) Subscriber độc lập lắng nghe submission.received + submission.graded
```

---

## 2. Kiến trúc hệ thống

### 2.1. Phần 2 — `PubSubDemo` (Topic Exchange)

```text
EventPublisher ──(routingKey)──► [Topic Exchange: demo.events]
                                      ├── binding "order.*" ──► queue demo.subscriber.order.star  ──► EventSubscriber(order.*)
                                      ├── binding "user.*"  ──► queue demo.subscriber.user.star   ──► EventSubscriber(user.*)
                                      └── binding "#"       ──► queue demo.subscriber.hash        ──► EventSubscriber(#)
```

- Mỗi subscriber tự tạo hàng đợi riêng (`durable: false, exclusive: true, autoDelete: true`) nên một sự kiện phát ra được **fan-out** đồng thời tới mọi subscriber có binding khớp.
- `EventSubscriber` lưu tập `EventId` đã xử lý trong `ConcurrentDictionary<string, byte>` để đảm bảo **idempotency** (bỏ qua sự kiện trùng `EventId`, vẫn gửi `BasicAckAsync` để không kẹt hàng đợi).
- Hỗ trợ tiến hóa schema tương thích ngược (`v2` bổ sung trường `Priority = "High"`, subscriber v1 vẫn deserialize bình thường mà không lỗi).

### 2.2. Phần 3 + Phần 5 (BT1 & BT3) — `EventDrivenNotificationSystem` (EduSubmit 7.3)

```text
Submission.RealtimeClient ──1. Connect & WatchSubmission(601)──► Notification.Api (:5300, SignalR Hub /hubs/submissions)
          │                                                              ▲
          │ 2. POST /api/submissions (202 Accepted, id=601)              │ 6. Push "SubmissionGraded" tới group submission:601
          ▼                                                              │
   Submission.Api (:5200)                                                │
      ├──(a) Queue: edusubmit.grading.jobs ──► Grading.Worker            │
      │                                           │ (3. Chấm 2s)         │
      │                                           ▼ 4. Publish TRƯỚC ACK │
      └──(b, BT1) "submission.received" ──► [Topic Exchange: edusubmit.submission.events]
                                                  ├── "submission.graded" ──► Queue: edusubmit.notifications.submission-graded
                                                  │                              └──► Notification.Api (lưu Store + ghi notifications.jsonl [BT3] + SignalR)
                                                  └── "submission.received" + "submission.graded"
                                                                          ──► Queue: edusubmit.analytics.submission-events
                                                                                 └──► Analytics.Worker (BT1: thống kê realtime)
```

---

## 3. Hướng dẫn khởi chạy

### Bước 0: Khởi động RabbitMQ bằng Docker

> **Lưu ý:** Cần mở **Docker Desktop** trước khi chạy lệnh bên dưới.

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc241200006 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

- RabbitMQ AMQP: `localhost:5672`
- RabbitMQ Management UI: http://localhost:15672 (tài khoản mặc định: `guest` / `guest`, tên node: `rabbit@rmq-dtc241200006`).

### Bước 1: Chạy Phần 2 (`PubSubDemo`)

Mở 4 cửa sổ PowerShell tại `Bai7/PubSubDemo`:

```powershell
# Terminal 1 - Subscriber nhận sự kiện đơn hàng
dotnet run --project src/EventSubscriber -- "order.*"

# Terminal 2 - Subscriber nhận sự kiện người dùng
dotnet run --project src/EventSubscriber -- "user.*"

# Terminal 3 - Subscriber nhận tất cả sự kiện
dotnet run --project src/EventSubscriber -- "#"

# Terminal 4 - Publisher phát các kịch bản kiểm thử
dotnet run --project src/EventPublisher -- all
dotnet run --project src/EventPublisher -- dup
dotnet run --project src/EventPublisher -- v2
dotnet run --project src/EventPublisher -- order.created.v2 1   # Phá thử PT1
```

### Bước 2: Chạy Phần 3 + BT1 + BT3 (`EventDrivenNotificationSystem`)

Mở 5 cửa sổ PowerShell tại `Bai7/EventDrivenNotificationSystem`:

```powershell
# Terminal 1 - Submission.Api (http://localhost:5200)
dotnet run --project src/Submission.Api

# Terminal 2 - Notification.Api (http://localhost:5300)
dotnet run --project src/Notification.Api

# Terminal 3 - Grading.Worker
dotnet run --project src/Grading.Worker

# Terminal 4 - Analytics.Worker (BT1)
dotnet run --project src/Analytics.Worker

# Terminal 5 - Submission.RealtimeClient (kiểm thử luồng realtime end-to-end)
dotnet run --project src/Submission.RealtimeClient
```

Hoặc gửi lần lượt 9 ca kiểm thử trong file [requests.http](EventDrivenNotificationSystem/requests.http) bằng tiện ích REST Client / JetBrains HTTP Client.

---

## 4. Kết quả biên dịch & Kiểm chứng kịch bản

### 4.1. Biên dịch hai solution

| Solution | Lệnh kiểm tra | Kết quả |
| --- | --- | --- |
| `PubSubDemo` (3 projects) | `dotnet build` | `Build succeeded — 0 Warning(s), 0 Error(s)` |
| `EventDrivenNotificationSystem` (6 projects gồm BT1) | `dotnet build` | `Build succeeded — 0 Warning(s), 0 Error(s)` |

### 4.2. Kịch bản Phần 2 (`PubSubDemo`: P0–P7)

| Mã | Kịch bản kiểm thử | Hành vi hệ thống thiết kế & xác minh |
| --- | --- | --- |
| **P0** | Chạy RabbitMQ với `--hostname rmq-dtc241200006` | Management UI hiện node `rabbit@rmq-dtc241200006`, các kết nối hiển thị rõ `EventPublisher-dtc241200006`, `EventSubscriber-*-dtc241200006`. |
| **P1–P3** | Khởi chạy 3 subscriber `order.*`, `user.*`, `#` | Tự khai báo topic exchange `demo.events` và 3 hàng đợi `exclusive, autoDelete` riêng biệt. |
| **P4** | Chạy `EventPublisher all` | Phát 5 sự kiện (`order.created`, `order.paid`, `order.shipped`, `user.registered`, `user.updated`) với mã `EVT-0006-XXXXXX`. Subscriber `order.*` nhận 3, `user.*` nhận 2, `#` nhận đủ 5. |
| **P5** | Chạy `EventPublisher order.created 3` | Phát 3 sự kiện `order.created`; `order.*` và `#` cùng nhận đủ 3, `user.*` nhận 0. |
| **P6** | Chạy `EventPublisher dup` (Idempotency) | Phát cùng một `EventId` 2 lần lên `order.paid`. Subscriber xử lý lần 1 và in `Bo qua trung lap: EVT-0006-...` ở lần 2 nhưng vẫn `BasicAckAsync`. |
| **P7** | Chạy `EventPublisher v2` (Backward compatibility) | Payload bổ sung trường `Priority = "High"` và `Version = "2.0"`. Subscriber v1 bỏ qua trường lạ và deserialize thành công bản ghi `DemoEvent` mà không văng ngoại lệ. |

### 4.3. Kịch bản Phần 3 (`EventDrivenNotificationSystem`: E1–E9)

| Mã | Kịch bản kiểm thử | Kết quả mong đợi & đối chiếu |
| --- | --- | --- |
| **E1–E2** | `GET http://localhost:5200/` và `GET http://localhost:5300/` | Cả hai API trả `200 OK`, hiển thị `mssv = "dtc241200006"`, `submissionIdBase = 600`, đúng tên queue/exchange/hub. |
| **E3** | `POST http://localhost:5200/api/submissions` (40–79 ký tự) | Trả `202 Accepted` ngay lập tức (< 50ms), `submissionId = 601`, `status = "Processing"`, header `Location: /api/submissions/601`. |
| **E4** | `Grading.Worker` xử lý job `#601` | Chờ 2 giây, chấm `score = 8`, phát `submission.graded` lên `edusubmit.submission.events` **trước** khi gọi `BasicAckAsync`. |
| **E5** | `Notification.Api` nhận sự kiện `submission.graded` | Ghi 1 dòng JSON vào `notifications.jsonl` (BT3), lưu vào `NotificationStore`, đẩy SignalR `"SubmissionGraded"` tới group `submission:601`, rồi mới `BasicAckAsync`. |
| **E6** | `GET http://localhost:5300/api/submissions/601/notifications` (Ca 5) | Trả `200 OK` gồm `submissionId = 601`, `"status": "Graded"`, `score = 8`, `feedback`, `gradedAt`, `notifiedAt` (trước khi chấm xong hoặc mã `99999` ở Ca 6 trả `404 Not Found`). |
| **E7** | Chạy `Submission.RealtimeClient` | Kết nối Hub `/hubs/submissions`, nộp bài qua HTTP 202, gọi `WatchSubmission(id)` và sau ~2 giây in `SignalR: submission 601 da cham xong, score=8` (không cần polling). |
| **E8** | Validation & 404 (`requests.http` Ca 6, Ca 7, Ca 8) | Ca 6 (`99999/notifications`) → `404 Not Found`; Ca 7 (`99999`) → `404 Not Found`; Ca 8 (JSON hỏng) → `400 Bad Request`. |
| **E9** | `POST http://localhost:5300/hubs/submissions/negotiate?negotiateVersion=1` | Trả `200 OK` chứa `connectionId` và danh sách transport (`WebSockets`, `ServerSentEvents`, `LongPolling`). |

---

## 5. Kết quả 4 tình huống Phá thử (Phần 4: PT1–PT4)

| Mã | Thao tác phá thử (đúng theo hướng dẫn) | Dự đoán trước khi chạy | Kết quả thực tế & Giải thích kỹ thuật | Ảnh minh chứng |
| --- | --- | --- | --- | :---: |
| **PT1** | `PubSubDemo`: đang chạy `order.*`, bật thêm `dotnet run --project src/EventSubscriber -- "order.#"`, rồi chạy `dotnet run --project src/EventPublisher -- order.created.v2` (`anh/PT1.png`: 3 cửa sổ `publisher`, `order.*`, `order.#`). | `order.*` **không** in dòng `Nhan`; `order.#` **có** in dòng `Nhan`. | Đúng như dự đoán. Routing key `order.created.v2` gồm **3 từ** ngăn cách bởi dấu `.`. Trong Topic Exchange, `*` chỉ khớp **đúng 1 từ** nên `order.*` chỉ khớp khóa 2 từ (`order.created`), còn `#` khớp **0 hoặc nhiều từ** nên `order.#` khớp cả `order.created.v2`. | ![PT1](anh/PT1.png) |
| **PT2** | `EduSubmit`: nhấn `Ctrl+C` tắt `Notification.Api`, gửi Ca 3 trong `requests.http` **hai lần**, mở tab `Queues` (`anh/PT2a.png`), sau đó bật lại `Notification.Api` (`anh/PT2b.png`). | Worker vẫn chấm bình thường không lỗi; 2 sự kiện nằm chờ ở cột `Ready = 2` (`Consumers = 0`); bật lại `Notification.Api` sẽ nhận bù cả 2 sự kiện. | Đúng như dự đoán. Khác với `P4-3` (phát khi chưa có hàng đợi nào bind thì sự kiện bị mất) và `PubSubDemo` (hàng đợi `exclusive, autoDelete`), `Notification.Api` khai báo hàng đợi `edusubmit.notifications.submission-graded` với **`durable: true, exclusive: false, autoDelete: false`** đã bind sẵn. Khi tắt dịch vụ, RabbitMQ giữ lại cả 2 thông điệp chờ (`Ready = 2`); bật lại thì nhận bù đầy đủ và ghi cả 2 dòng vào `notifications.jsonl`. | ![PT2a](anh/PT2a.png)<br>![PT2b](anh/PT2b.png) |
| **PT3** | Sửa tạm trong `Grading.Worker/Program.cs`: đổi `routingKey` thành `"submission.grade"` (thiếu chữ `d`), `Ctrl+C` chạy lại worker rồi chạy `Submission.RealtimeClient` (`anh/PT3.png`: code đã sửa + cửa sổ worker + máy khách). Xong sửa lại đúng `MessagingNames.SubmissionGradedRoutingKey`. | Worker vẫn chấm xong và không báo lỗi; máy khách chờ hết 15 giây rồi báo quá thời gian chờ thông báo. | Đúng như dự đoán. Trong RabbitMQ Pub/Sub, khi publish lên Topic Exchange với `mandatory: false` và routing key `"submission.grade"` không khớp binding `"submission.graded"` của bất kỳ hàng đợi nào, RabbitMQ **lặng lẽ loại bỏ (drop)** thông điệp mà không ném ngoại lệ về phía worker. Vì vậy lỗi gõ sai routing key rất khó phát hiện nếu không dùng hằng số chung (`MessagingNames.SubmissionGradedRoutingKey`) trong `EduSubmit.Contracts`. | ![PT3](anh/PT3.png) |
| **PT4** | `PubSubDemo`: bật `order.*`, chạy `EventPublisher -- dup` (`anh/PT4a.png`). Sau đó comment khối `if (!processedIds.TryAdd(...)) { ... }` trong `EventSubscriber/Program.cs`, chạy lại subscriber và phát `-- dup` lần nữa (`anh/PT4b.png`). Xong bỏ comment. | Có khối idempotency (`PT4a`): 1 dòng `Nhan` + 1 dòng `Bo qua trung lap`. Comment khối (`PT4b`): cùng `EventId` bị in `Nhan` **2 lần**. | Đúng như dự đoán. RabbitMQ đảm bảo **at-least-once delivery** nên trùng thông điệp có thể xảy ra khi mạng lỗi hoặc consumer sập trước khi ACK. Nếu bỏ kiểm tra idempotency (`PT4b`), sự kiện `order.paid` bị xử lý 2 lần — trong hệ thống thật có thể gây **trừ tiền 2 lần, xuất kho 2 đơn hoặc cộng điểm trùng**. | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |

---

## 6. Bài tập tự làm đã hoàn thiện (Phần 5: BT1 & BT3)

### 6.1. BT1 — Bổ sung `Analytics.Worker` và sự kiện `submission.received`

- **Mục tiêu:** Chứng minh tính mở rộng (*Open/Closed*, *Loose Coupling*) của kiến trúc Pub/Sub: thêm một dịch vụ thống kê mới mà **không sửa** `Grading.Worker` hay `Notification.Api`.
- **Triển khai:**
  1. Trong [Messages.cs](EventDrivenNotificationSystem/src/EduSubmit.Contracts/Messages.cs), bổ sung hằng số `SubmissionReceivedRoutingKey = "submission.received"`, `AnalyticsQueue = "edusubmit.analytics.submission-events"` và record `SubmissionReceivedEvent`.
  2. Trong [Submission.Api/Program.cs](EventDrivenNotificationSystem/src/Submission.Api/Program.cs), sau khi đẩy `GradingJobMessage` vào `edusubmit.grading.jobs`, API phát thêm sự kiện `SubmissionReceivedEvent` lên topic exchange `edusubmit.submission.events` với routing key `submission.received`.
  3. Tạo mới project [Analytics.Worker/Program.cs](EventDrivenNotificationSystem/src/Analytics.Worker/Program.cs) với `ClientProvidedName = "Analytics.Worker-dtc241200006"`, khai báo durable queue `edusubmit.analytics.submission-events`, bind cả 2 routing key `submission.received` và `submission.graded`, tự động thống kê realtime: tổng số bài đã nộp, số bài đã chấm, số bài đang chờ, và điểm trung bình.

### 6.2. BT3 — Ghi log JSON Lines (`notifications.jsonl`) và giải thích `requeue: false`

- **Triển khai:** Trong [Notification.Api/Program.cs](EventDrivenNotificationSystem/src/Notification.Api/Program.cs), mỗi khi nhận `SubmissionGradedEvent`, `RabbitMqGradedEventSubscriber` tuần tự hóa `SubmissionNotification` thành 1 dòng JSON và nối vào file `notifications.jsonl` (bảo vệ truy cập đồng thời bằng `SemaphoreSlim`).
- **Xử lý lỗi ghi file:** Khối `try/catch` bao quanh `File.AppendAllTextAsync`; nếu ghi file thất bại sẽ ghi log lỗi chi tiết và gọi:
  ```csharp
  await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
  ```
- **Tại sao PHẢI dùng `requeue: false` mà không dùng `requeue: true`?**
  - Các lỗi ghi file trên đĩa (hết dung lượng ổ cứng, đường dẫn không hợp lệ, thiếu quyền ghi/read-only, file bị khóa dai dẳng) thường **không tự khắc phục trong vài mili-giây**.
  - Nếu đặt `requeue: true`, RabbitMQ sẽ ngay lập tức đẩy lại đúng thông điệp đó về đầu hàng đợi → `Notification.Api` lại đọc ngay lập tức → lại lỗi ghi file → lại `NACK(requeue: true)`. Quá trình này tạo thành **vòng lặp vô hạn (*infinite poison-message loop*)**, làm nghẽn toàn bộ consumer (`prefetchCount = 1`), chiếm 100% CPU và làm phình to log.
  - Dùng `requeue: false` giúp cắt đứt vòng lặp nóng. Trong môi trường production, kết hợp `requeue: false` với **Dead Letter Exchange (DLX)** và **Dead Letter Queue (DLQ)** để giữ lại các thông điệp lỗi phục vụ cảnh báo và replay sau khi đã sửa sự cố ổ đĩa.

---

## 7. Trả lời câu hỏi thảo luận cuối bài

> **Câu hỏi:** *Vì sao sau khi `Grading.Worker` đã chấm xong và `Notification.Api` đã có điểm, gọi `GET /api/submissions/601` trên `Submission.Api` vẫn trả về `status = "Processing"`? Làm sao để `Submission.Api` tự cập nhật thành `"Graded"` mà KHÔNG cần `Grading.Worker` gọi HTTP ngược về `Submission.Api`?*

**Trả lời:**
1. **Nguyên nhân:** Ở phiên bản hiện tại, `Submission.Api` chỉ đóng vai trò **producer** (tạo bản ghi với `Status = "Processing"`, đẩy job chấm bài và phát `submission.received`), chứ chưa lắng nghe sự kiện kết quả `submission.graded`. Nhờ thiết kế này, `Grading.Worker` không hề biết địa chỉ HTTP của `Submission.Api`.
2. **Giải pháp theo đúng kiến trúc Event-Driven (Pub/Sub):**
   - Bổ sung một `BackgroundService` bên trong `Submission.Api` đóng vai trò **subscriber độc lập** của topic exchange `edusubmit.submission.events`.
   - Khai báo một **durable queue riêng** cho `Submission.Api`, ví dụ `edusubmit.submissions.status-updater`, và bind vào routing key `submission.graded` (không dùng chung queue với `Notification.Api` hay `Analytics.Worker` để cả 3 service cùng nhận bản sao sự kiện).
   - Khi nhận `SubmissionGradedEvent`, `Submission.Api` cập nhật bản ghi trong `SubmissionStore` (hoặc cơ sở dữ liệu) từ `Processing` → `Graded` kèm `Score`, `Feedback`, `GradedAt` (xử lý idempotent theo `SubmissionId`), sau đó gọi `BasicAckAsync`.
3. **Ưu điểm:** `Grading.Worker` giữ nguyên 100% tính độc lập (*loose coupling*), không gặp lỗi mất đồng bộ khi `Submission.Api` tạm khởi động lại (vì queue durable giữ lại sự kiện), và dễ dàng mở rộng thêm các dịch vụ khác cùng lắng nghe `submission.graded`.

---

## 8. Ảnh chụp minh chứng (đúng tiêu chí chấm Bài 7 — lưu trong `anh/`, tất cả PNG ≤ 1 MB)

### 8.1. Minh chứng chạy đúng (`B1` – `B6`)

- [x] **`B1_build.png`** — Kết quả biên dịch (`dotnet build`) không lỗi:

  ![B1_build](anh/B1_build.png)

- [x] **`B1a_docker_rabbitmq.png`** — PowerShell chạy `docker run ... --hostname rmq-dtc241200006`:

  ![B1a_docker_rabbitmq](anh/B1a_docker_rabbitmq.png)

- [x] **`B1b_rabbitmq_overview.png`** — Trình duyệt RabbitMQ trang **Overview** hiện `rabbit@rmq-dtc241200006` ở góc phải:

  ![B1b_rabbitmq_overview](anh/B1b_rabbitmq_overview.png)

- [x] **`B2_student_info.png`** — Khai báo định danh sinh viên trong `StudentInfo.cs` (`dtc241200006`, `EVT-0006-...`, `SubmissionIdBase = 600`):

  ![B2_student_info](anh/B2_student_info.png)

- [x] **`B2.png`** — `PubSubDemo`: 4 cửa sổ trên cùng màn hình (`EventPublisher all`, `order.*` nhận 3 dòng, `user.*` nhận 2 dòng, `#` nhận 5 dòng) thấy `EVT-0006-...` và `[dtc241200006]`:

  ![B2](anh/B2.png)

- [x] **`B3.png`** — RabbitMQ UI tab **Exchanges** → `demo.events` → bảng **Bindings** có 3 dòng (`order.*`, `user.*`, `#`), thấy `rabbit@rmq-dtc241200006` ở góc phải:

  ![B3](anh/B3.png)

- [x] **`B4.png`** — `EduSubmit`: 4 cửa sổ `Submission.Api`, `Notification.Api`, `Grading.Worker`, `Submission.RealtimeClient` in `SignalR: submission 601 da cham xong, score=...`:

  ![B4](anh/B4.png)

- [x] **`B5.png`** — RabbitMQ UI tab **Connections** thấy `Grading.Worker-dtc241200006`, `Notification.Api-dtc241200006` và `rabbit@rmq-dtc241200006` ở góc phải:

  ![B5](anh/B5.png)

- [x] **`B6.png`** — VS Code: bên trái mở `requests.http`, bên phải là phản hồi **Ca 5** (`200 OK`, `"status": "Graded"`, `submissionId: 601`, `studentId: "dtc241200006"`):

  ![B6](anh/B6.png)

- [x] **`B7.png`** *(BT1 cộng điểm)* — 4 cửa sổ (`Submission.Api`, `Grading.Worker`, `Analytics.Worker`, client) cho thấy `Analytics.Worker` nhận đủ cả `submission.received` và `submission.graded` (mã bài `#603`, MSSV `dtc241200006`, `score=8`, `diem TB=8.00`):

  ![B7](anh/B7.png)

### 8.2. Minh chứng 4 tình huống Phá thử (`PT1` – `PT4`)

- [x] **`PT1.png`** — Phá thử PT1: 3 cửa sổ (`EventPublisher -- order.created.v2`, `order.*` không nhận, `order.#` nhận):

  ![PT1](anh/PT1.png)

- [x] **`PT2a.png`** — Phá thử PT2a (tắt `Notification.Api`, gửi Ca 3 hai lần): tab **Queues** hiện `edusubmit.notifications.submission-graded` với `Ready = 2`, `Consumers = 0`:

  ![PT2a](anh/PT2a.png)

- [x] **`PT2b.png`** — Phá thử PT2b (bật lại `Notification.Api`): cửa sổ `Notification.Api` nhận bù 2 sự kiện:

  ![PT2b](anh/PT2b.png)

- [x] **`PT3.png`** — Phá thử PT3: sửa tạm `"submission.grade"` (thiếu `d`) ở `Grading.Worker` + worker + máy khách chờ quá 15 giây:

  ![PT3](anh/PT3.png)

- [x] **`PT4a.png`** — Phá thử PT4a (có khối `if (!processedIds.TryAdd(...))`): `order.*` nhận 1 lần và in `Bo qua trung lap` khi phát `-- dup`:

  ![PT4a](anh/PT4a.png)

- [x] **`PT4b.png`** — Phá thử PT4b (đã comment khối idempotency): `order.*` in `Nhan` cùng `EventId` 2 lần khi phát `-- dup`:

  ![PT4b](anh/PT4b.png)
