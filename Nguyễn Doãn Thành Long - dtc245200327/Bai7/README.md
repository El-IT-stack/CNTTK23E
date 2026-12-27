# BÀI 7: EVENT-DRIVEN VÀ PUB/SUB VỚI RABBITMQ

## 1. Thông tin sinh viên

- **Họ và tên:** Nguyễn Doãn Thành Long
- **Mã số sinh viên (MSSV):** `dtc245200327`
- **Lớp:** `CNTTK23E`
- **Môn học:** Phát triển ứng dụng phân tán
- **Ngày thực hiện:** 23/12/2026

Dấu vết MSSV trong bài (chống sao chép):

| Ở đâu | Giá trị |
|---|---|
| `StudentInfo.Mssv` (cả hai solution) | `dtc245200327` |
| Tên máy RabbitMQ | `rabbit@rmq-dtc245200327` |
| Mã sự kiện PubSubDemo | `EVT-0327-xxxxxx` |
| Mã bài nộp EduSubmit | `32701`, `32702`, … (`0327 × 100 + 1`) |
| Tên kết nối (tab Connections) | `EventPublisher-dtc245200327`, `Grading.Worker-dtc245200327`, `Notification.Api-dtc245200327`, `Analytics.Worker-dtc245200327` |

---

## 2. Giới thiệu tổng quan

Bài 7 chuyển từ **hàng đợi công việc** (Bài 6: một job → đúng một worker, bên gửi biết tên hàng đợi) sang **pub/sub hướng sự kiện**: bên phát chỉ thông báo một *sự thật đã xảy ra* lên **topic exchange**; ai quan tâm tự tạo **hàng đợi riêng** và **bind** vào exchange theo mẫu routing key; mỗi bên nhận một **bản sao**. Bên phát không biết ai nhận.

1. **Phần 2 – `PubSubDemo`**
   - `EventContracts`: `StudentInfo`, tên exchange `demo.events`, 5 routing key (`order.created|paid|shipped`, `user.registered|updated`), record `DemoEvent(EventId, EventType, Message, Version, Timestamp)`.
   - `EventPublisher`: khai báo topic exchange (durable), phát sự kiện với `MessageId`, `Type`, `Persistent`. Có các chế độ `all` (mặc định), `dup` (cùng EventId hai lần), `v2` (thêm trường `Priority`), hoặc một routing key bất kỳ kèm số lượng.
   - `EventSubscriber`: nhận mẫu bind từ dòng lệnh (`order.*`, `user.*`, `#`, …), tạo hàng đợi riêng `exclusive + autoDelete`, bind, nhận tin với `autoAck: false`, chống xử lý trùng bằng `ConcurrentDictionary` theo `EventId`.
2. **Phần 3 – `EventDrivenNotificationSystem` (EduSubmit 7.3)**
   - `EduSubmit.Contracts`: hàng đợi job `edusubmit.grading.jobs`, exchange `edusubmit.submission.events`, routing key `submission.graded` (+ `submission.received` cho BT1), hàng đợi riêng `edusubmit.notifications.submission-graded` và `edusubmit.analytics.submission-events`, các record job/sự kiện/DTO.
   - `Submission.Api` (cổng **5200**): nhận bài, đẩy job, trả **202** ngay. Không biết Notification.Api tồn tại. (BT1: phát thêm `submission.received`.)
   - `Grading.Worker`: nhận job, chấm 2 giây, **phát `submission.graded` trước rồi mới ack job**.
   - `Notification.Api` (cổng **5300**): `BackgroundService` nghe hàng đợi bền đã bind `submission.graded`, lưu vào kho, cho đọc lại bằng GET, và đẩy **SignalR** tới nhóm `submission:<id>`. (BT3: ghi thêm `notifications.jsonl`.)
   - `Submission.RealtimeClient`: nối SignalR tới 5300, nộp bài qua REST tới 5200, vào nhóm theo dõi, chờ thông báo tối đa 15 giây.
   - `Analytics.Worker` (BT1): subscriber thứ ba, đếm số bài đã nhận / đã chấm.

---

## 3. Cấu trúc thư mục `Bai7/`

```text
Bai7/
├── anh/                                  # Ảnh minh chứng B1–B7, PT1–PT4
├── PubSubDemo/
│   ├── src/
│   │   ├── EventContracts/      (StudentInfo.cs, EventContracts.cs)
│   │   ├── EventPublisher/      (Program.cs)
│   │   └── EventSubscriber/     (Program.cs)
│   ├── .gitignore
│   └── PubSubDemo.slnx
├── EventDrivenNotificationSystem/
│   ├── src/
│   │   ├── EduSubmit.Contracts/        (StudentInfo.cs, Messages.cs)
│   │   ├── Submission.Api/             (Program.cs, launchSettings 5200, appsettings.json)
│   │   ├── Grading.Worker/             (Program.cs)
│   │   ├── Notification.Api/           (Program.cs, launchSettings 5300, appsettings.json)
│   │   ├── Submission.RealtimeClient/  (Program.cs)
│   │   └── Analytics.Worker/           (Program.cs – BT1)
│   ├── .gitignore
│   ├── EventDrivenNotificationSystem.slnx
│   └── requests.http                   (9 ca)
└── README.md
```

---

## 4. Chuẩn bị (Bước 0)

```powershell
docker rm -f edusubmit-rabbitmq
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200327 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

| Mã | Kiểm tra | Mong đợi | Thực tế | KQ |
|---|---|---|---|---|
| P0-1 | Overview, góc phải trên | `rabbit@rmq-dtc245200327` | `rabbit@rmq-dtc245200327` | ĐẠT |
| P0-2 | Tab Exchanges lúc đầu | Chỉ `amq.*` và `(AMQP default)` | Đúng | ĐẠT |

📷 **B1** – PowerShell chạy `docker run ... --hostname rmq-dtc245200327` + trang Overview.

![B1 - RabbitMQ mang MSSV](anh/B1.png)

---

## 5. Phần 2 – PubSubDemo

### 5.1. Cách chạy

```powershell
cd Bai7/PubSubDemo
dotnet build
dotnet run --project src/EventSubscriber -- "order.*"   # cửa sổ 1
dotnet run --project src/EventSubscriber -- "user.*"    # cửa sổ 2
dotnet run --project src/EventSubscriber -- "#"         # cửa sổ 3
dotnet run --project src/EventPublisher                 # cửa sổ 4  (thêm: -- dup | -- v2 | -- order.created.v2)
```

### 5.2. Kết quả kiểm thử (chạy thật)

| Mã | Mong đợi | Thực tế | KQ |
|---|---|---|---|
| P1-1 | `dotnet build` 0 lỗi | `0 Warning(s) 0 Error(s)` | ĐẠT |
| P1-2 | `.slnx` có 3 project | 3 dòng `<Project Path=...>` | ĐẠT |
| P4-1 | 5 dòng `Da phat`, mã `EVT-0327-…` | `[dtc245200327] [10:16:48] Da phat EVT-0327-cdf5ab key=order.created (155 byte)` … 5 dòng | ĐẠT |
| P6-1 | `order.*` nhận 3 | `EVT-0327-cdf5ab [order.created]`, `EVT-0327-31dfa2 [order.paid]`, `EVT-0327-de0809 [order.shipped]` | ĐẠT |
| P6-2 | `user.*` nhận 2 | `EVT-0327-19e3f2 [user.registered]`, `EVT-0327-a9f8ab [user.updated]` | ĐẠT |
| P6-3 | `#` nhận 5 | Đủ 5 dòng, từ `EVT-0327-cdf5ab` đến `EVT-0327-a9f8ab` | ĐẠT |
| P6-4 | Cùng sự kiện ở 2 cửa sổ có cùng EventId | `EVT-0327-cdf5ab` có ở cả `order.*` và `#` (bản sao) | ĐẠT |
| P6-5 | Bindings của `demo.events` có 3 dòng | `demo.subscriber.hash #`, `demo.subscriber.order.star order.*`, `demo.subscriber.user.star user.*` | ĐẠT |
| P7-1 | `-- dup`: lần 1 Nhan, lần 2 Bo qua | `Nhan: EVT-0327-f5dc55 [order.paid] ... (lan 1)` rồi `Bo qua trung lap: EVT-0327-f5dc55` | ĐẠT |
| P7-2 | `-- v2`: subscriber cũ vẫn đọc, `v2.0` | `Nhan: EVT-0327-8ea644 [order.created] v2.0 - Don hang moi (phien ban 2.0, co Priority)` | ĐẠT |
| P7-3 | Bật thêm `order.*` thứ hai → sập | `RESOURCE_LOCKED - cannot obtain exclusive access to locked queue 'demo.subscriber.order.star'` | ĐẠT |

Kết quả mẫu cửa sổ `order.*`:

```text
[dtc245200327] Subscriber dang lang nghe: exchange=demo.events, pattern=order.*
[dtc245200327] Queue: demo.subscriber.order.star
[dtc245200327] Nhan Ctrl+C de dung.
[dtc245200327] [10:16:48] Nhan: EVT-0327-cdf5ab [order.created] v1.0 - Su kien order.created
[dtc245200327] [10:16:49] Nhan: EVT-0327-31dfa2 [order.paid] v1.0 - Su kien order.paid
[dtc245200327] [10:16:49] Nhan: EVT-0327-de0809 [order.shipped] v1.0 - Su kien order.shipped
```

📷 **B2** – 4 cửa sổ (publisher + `order.*` 3 dòng + `user.*` 2 dòng + `#` 5 dòng).

![B2 - 4 cua so pub/sub](anh/B2.png)

📷 **B3** – Exchanges → `demo.events` → Bindings 3 dòng, góc phải `rabbit@rmq-dtc245200327`.

![B3 - Bindings demo.events](anh/B3.png)

### 5.3. Bài học Phần 2

- **P4-3:** exchange **không giữ tin**. Phát lúc chưa có hàng đợi nào bind thì sự kiện mất hẳn (khác hàng đợi Bài 6 luôn giữ tin chờ).
- **P5-3:** một lần phát, tin `order.*` nằm ở **cả hai** hàng đợi `order.star` và `hash`: exchange **chép**, không chia.
- **P7-2:** thêm trường mới (tương thích tiến) không làm hỏng bên nhận cũ vì `JsonSerializer` bỏ qua trường lạ; đổi tên/xóa trường thì bên cũ đọc ra `null`.
- **P7-3:** hàng đợi `exclusive` chỉ thuộc một kết nối. Muốn chia việc → dùng chung hàng đợi thường (Bài 6); muốn cùng nhận bản sao → mỗi bên một hàng đợi.

---

## 6. Phần 3 – EduSubmit 7.3 (EventDrivenNotificationSystem)

### 6.1. Luồng xử lý

```text
Client --POST--> Submission.Api(5200) --job--> [edusubmit.grading.jobs] --> Grading.Worker
                       |                                                       |
                       | (BT1) submission.received                             | submission.graded
                       v                                                       v
                 ===================== exchange edusubmit.submission.events (topic) =====================
                       |                                   |
       bind submission.graded                 bind submission.received + submission.graded
                       v                                   v
 [edusubmit.notifications.submission-graded]   [edusubmit.analytics.submission-events]
                       v                                   v
              Notification.Api(5300)               Analytics.Worker (BT1)
                       |
                       +--SignalR "SubmissionGraded" nhóm submission:<id>--> Client
```

Worker **không** gọi Notification.Api; Submission.Api **không** nhắc tới cổng 5300. Mọi dịch vụ chỉ nói chuyện với RabbitMQ.

### 6.2. Cách chạy

```powershell
cd Bai7/EventDrivenNotificationSystem
dotnet build                                          # khi chưa có chương trình nào chạy
dotnet run --project src/Submission.Api               # 1. cổng 5200
dotnet run --project src/Notification.Api             # 2. cổng 5300
dotnet run --project src/Grading.Worker               # 3.
dotnet run --project src/Analytics.Worker             # (BT1)
dotnet run --project src/Submission.RealtimeClient    # 4. máy khách
```

### 6.3. Kết quả `requests.http` (chạy thật)

| Ca | Mong đợi | Thực tế | KQ |
|---|---|---|---|
| 1 | 200 | `Submission.Api (Bai 7) [dtc245200327] dang chay.` | ĐẠT |
| 2 | 200, có MSSV | `{"service":"Notification.Api","student":"dtc245200327","status":"running"}` | ĐẠT |
| 3 | 202 Processing, id `32701` | `202 Accepted`, `Location: /api/submissions/32701`, `{"submissionId":32701,"status":"Processing","statusUrl":"/api/submissions/32701"}` | ĐẠT |
| 5 (gửi ngay) | 404 (chưa chấm xong) | `404` | ĐẠT |
| 4 | 200 Processing | `{"submissionId":32701,"status":"Processing"}` | ĐẠT |
| 5 (sau 3 giây) | 200 Graded + score | `{"submissionId":32701,"studentId":"dtc245200327","score":8,"status":"Graded","gradedAt":"..."}` | ĐẠT |
| 6 | 404 | `404` | ĐẠT |
| 7 | 404 | `404` | ĐẠT |
| 8 | 400 | `400` | ĐẠT |
| 9 | 200, có connectionId + 3 cách truyền | `{"negotiateVersion":1,"connectionId":"7iYZMgTZRpcAhjaKJn9sqw",...,"availableTransports":[WebSockets, ServerSentEvents, LongPolling]}` | ĐẠT |

Kiểm tra khác:

| Mã | Mong đợi | Thực tế | KQ |
|---|---|---|---|
| E1-1 / E2-1 / E7-1 | `dotnet build` 0 lỗi | `0 Warning(s) 0 Error(s)` | ĐẠT |
| E5-1 | Worker in `Da phat event submission.graded` | `[11:01:36] Da cham submission 32701: score=8. Da phat event submission.graded.` | ĐẠT |
| E6-6 | Bindings exchange có `edusubmit.notifications.submission-graded / submission.graded` | Có (thêm 2 dòng của Analytics khi chạy BT1) | ĐẠT |
| E6-7 | Notification.Api in dòng nhận sự kiện | `[dtc245200327] Nhan event submission.graded: submission 32701 score=8 -> da gui SignalR nhom submission:32701` | ĐẠT |
| E8-1 | Máy khách nhận SignalR ~2 giây sau khi nộp | `11:01:34 → 11:01:36` | ĐẠT |
| E8-2 | Mã bài `<4 số cuối>01` | `32701` (lần nộp đầu, bằng máy khách) | ĐẠT |
| E8-3 | Tab Connections có worker + Notification.Api | `Grading.Worker-dtc245200327`, `Notification.Api-dtc245200327`, `Analytics.Worker-dtc245200327` | ĐẠT |

Kết quả 4 cửa sổ:

```text
--- Máy khách
[dtc245200327] Da ket noi SignalR: http://localhost:5300/hubs/submissions
[dtc245200327] [11:01:34] Da nop submission 32701, status=Processing
[dtc245200327] Dang theo doi submission:32701, cho toi da 15 giay...
[dtc245200327] [11:01:36] SignalR: submission 32701 da cham xong, score=8

--- Submission.Api
[dtc245200327] Nhan bai 32701, da day job vao hang doi va phat event submission.received

--- Grading.Worker
[dtc245200327] [11:01:36] Da cham submission 32701: score=8. Da phat event submission.graded.

--- Notification.Api
[dtc245200327] Ket noi _R5uapQaJe6Ytt5XYtp2XA theo doi submission:32701
[dtc245200327] Nhan event submission.graded: submission 32701 score=8 -> da gui SignalR nhom submission:32701
```

📷 **B4** – Submission.Api, Notification.Api, Grading.Worker và máy khách in `SignalR: submission 32701 da cham xong, score=8`.

![B4 - SignalR end-to-end](anh/B4.png)

📷 **B5** – tab Connections có `Analytics.Worker-dtc245200327`, `Grading.Worker-dtc245200327`, `Notification.Api-dtc245200327`, góc phải `rabbit@rmq-dtc245200327`.

![B5 - Connections](anh/B5.png)

📷 **B6** – `requests.http` bên trái, phản hồi ca 5 (`200`, `"status":"Graded"`) bên phải.

![B6 - requests.http ca 5](anh/B6.png)

### 6.4. Giải thích kỹ thuật

- **Publish trước, ack sau (worker):** sập sau khi phát mà chưa ack → job được giao lại → chấm và phát lại → bên nhận có thể nhận trùng (chữa được bằng idempotency như P7). Ngược lại ack trước rồi sập → sự kiện không bao giờ được phát → mất kết quả (không chữa được).
- **Hàng đợi bền của Notification.Api** (`durable: true, exclusive: false, autoDelete: false`): khác PubSubDemo, tắt dịch vụ thì hàng đợi vẫn còn và tiếp tục gom sự kiện.
- **BackgroundService + IHubContext:** một tiến trình hai vai: nghe RabbitMQ (dịch vụ ↔ dịch vụ) và đẩy SignalR (dịch vụ → máy khách). `IHubContext<SubmissionHub>` cho phép code ngoài hub gửi tới nhóm `submission:<id>`.
- **E6-5:** Submission.Api vẫn trả `Processing` vì kết quả đi theo sự kiện tới Notification.Api, không quay về API.

---

## 7. Phá thử PT1–PT4

> Cả bốn ca đã được chạy thật; code đã được hoàn nguyên sau PT3 và PT4.

### PT1 – Wildcard `*` và `#`

- **Thao tác:** chạy `order.*` và `order.#`, phát `-- order.created.v2`.
- **Dự đoán:** chỉ `order.#` nhận.
- **Kết quả thật:** cửa sổ `order.#` in `Nhan: EVT-0327-e749af [order.created.v2] v1.0 - Su kien order.created.v2 #1` (lúc 10:26:11, cửa sổ `#` cũng nhận); cửa sổ `order.*` không in gì mới.
- **Giải thích:** routing key `order.created.v2` có **3 từ**. `*` khớp **đúng một** từ nên `order.*` chỉ khớp key 2 từ; `#` khớp **không hoặc nhiều** từ nên `order.#` (và `#`) khớp.
![PT1 - order.* va order.#](anh/PT1.png)

### PT2 – Tắt Notification.Api

- **Thao tác:** tắt Notification.Api, gửi ca 3 hai lần (bài `32702`, `32703`), xem tab Queues, rồi bật lại.
- **Dự đoán:** worker không lỗi; 2 sự kiện nằm chờ trong hàng đợi bền; bật lại sẽ nhận đủ.
- **Kết quả thật:** worker in bình thường `[11:05:55] Da cham submission 32702: score=8. Da phat event submission.graded.` và `[11:06:05] ... 32703 ...`, không có lỗi. Tab Queues lúc 11:06:26: hàng đợi `edusubmit.notifications.submission-graded` có **Ready = 2, Consumers = 0**. Bật lại Notification.Api, ngay sau dòng `dang nghe event` in `Nhan event submission.graded: submission 32702 score=8 ...` và `... submission 32703 score=8 ...`.
- **Giải thích:** worker chỉ phát lên exchange, không phụ thuộc bên nhận còn sống hay không. Hàng đợi bền đã được bind từ trước nên exchange vẫn chép sự kiện vào đó. Khác P4-3: ở P4-3 chưa có hàng đợi nào bind nên sự kiện mất.
![PT2a - Queues Ready 2 + worker](anh/PT2a.png)

![PT2b - Notification.Api bat lai](anh/PT2b.png)

### PT3 – Gõ sai routing key `submission.grade`

- **Thao tác:** sửa tạm `routingKey: "submission.grade"` trong `PublishGradedEventAsync` của Grading.Worker, chạy lại worker và máy khách.
- **Dự đoán:** worker không báo lỗi; máy khách hết giờ.
- **Kết quả thật:** máy khách nộp bài `32704` lúc 11:09:22; worker vẫn in `[11:09:24] Da cham submission 32704: score=8. Da phat event submission.graded.`, **không có dòng lỗi nào**. Notification.Api không nhận gì (tệp `notifications.jsonl` cũng không có dòng `32704`). Máy khách sau 15 giây in `Qua thoi gian cho thong bao SubmissionGraded.`
- **Giải thích:** `mandatory: false` → không có binding nào khớp `submission.grade` thì RabbitMQ lặng lẽ bỏ tin. Routing key là **hợp đồng**; gõ lệch là lỗi "im lặng", vì vậy phải để hằng số chung trong `EduSubmit.Contracts`. (Đã sửa lại về `MessagingNames.SubmissionGradedRoutingKey`.)
![PT3 - sai routing key](anh/PT3.png)

### PT4 – Bỏ khối chống trùng

- **Thao tác:** chạy `order.*`, phát `-- dup`; sau đó comment khối `if (!processedIds.TryAdd(...)) { ... }`, chạy lại và phát `-- dup` lần nữa.
- **Dự đoán:** có khối → in 1 lần; bỏ khối → in 2 lần.
- **Kết quả thật:**
  - Có khối: `[10:40:16] Nhan: EVT-0327-f5dc55 [order.paid] ... (lan 1)` rồi `[10:40:17] Bo qua trung lap: EVT-0327-f5dc55` → xử lý **1** lần.
  - Bỏ khối: `[10:54:24] Nhan: EVT-0327-8755d1 ... (lan 1)` và `[10:54:25] Nhan: EVT-0327-8755d1 ... (lan 2 - TRUNG)` → xử lý **2** lần.
- **Giải thích:** RabbitMQ giao **ít nhất một lần**, nên bên nhận phải tự nhận ra tin trùng theo `EventId`. Trong hệ thống thật, xử lý hai lần sự kiện "đã thanh toán" có thể trừ tiền / cộng điểm / xuất hàng hai lần. (Đã bỏ comment.)
![PT4a - co khoi chong trung](anh/PT4a.png)

![PT4b - da comment khoi chong trung](anh/PT4b.png)

---

## 8. Bài tập

### BT1 – `Analytics.Worker` (subscriber thứ ba) ✅

- `Messages.cs`: thêm `SubmissionReceivedRoutingKey = "submission.received"`, `AnalyticsQueue = "edusubmit.analytics.submission-events"`, record `SubmissionReceivedEvent`.
- `Submission.Api`: sau khi đẩy job, phát `submission.received` lên cùng exchange (API vẫn không biết ai nhận).
- `Analytics.Worker`: hàng đợi bền riêng, bind **hai lần** (`submission.received`, `submission.graded`), đếm theo `eventArgs.RoutingKey`.
- **Không sửa** Grading.Worker và Notification.Api cho BT1.

Kết quả thật:

```text
[dtc245200327] Analytics.Worker dang nghe submission.received + submission.graded
[dtc245200327] [11:01:34] submission.received  {"SubmissionId":32701,"AssignmentId":1,"StudentId":"dtc245200327","ReceivedAt":"2026-12-23T04:01:34.2232447+00:00"}
[dtc245200327]     Thong ke: da nhan 1 bai, da cham 0 bai
[dtc245200327] [11:01:36] submission.graded    {"SubmissionId":32701,"AssignmentId":1,"StudentId":"dtc245200327","Score":8,"Status":"Graded","GradedAt":"2026-12-23T04:01:36.4215445+00:00"}
[dtc245200327]     Thong ke: da nhan 1 bai, da cham 1 bai
```

📷 **B7** – cửa sổ Analytics.Worker.

![B7 - Analytics.Worker](anh/B7.png)

### BT3 – Nhật ký thông báo `notifications.jsonl` ✅

Notification.Api ghi mỗi sự kiện thành một dòng JSON vào `src/Notification.Api/notifications.jsonl` bằng `File.AppendAllTextAsync` trước khi lưu/đẩy SignalR. Nếu ghi tệp lỗi (`IOException`, `UnauthorizedAccessException`) → `BasicNackAsync(..., requeue: false)`. Tệp này nằm trong `.gitignore`. Nội dung thật sau buổi chụp ảnh có 3 dòng `32701–32703`, không có `32704`: đúng với PT3, sự kiện gửi sai routing key đã bị bỏ nên không đến Notification.Api.

```text
{"SubmissionId":32701,"AssignmentId":1,"StudentId":"dtc245200327","Score":8,"Status":"Graded","GradedAt":"2026-12-23T04:01:36.4215445+00:00"}
{"SubmissionId":32702,"AssignmentId":1,"StudentId":"dtc245200327","Score":8,"Status":"Graded","GradedAt":"2026-12-23T04:05:55.6306614+00:00"}
{"SubmissionId":32703,"AssignmentId":1,"StudentId":"dtc245200327","Score":8,"Status":"Graded","GradedAt":"2026-12-23T04:06:05.6820923+00:00"}
```

**Vì sao không `requeue: true`?** Lỗi ghi tệp thường kéo dài (đĩa đầy, sai quyền, tệp bị khóa). Đưa tin lại hàng đợi thì nó được giao lại ngay, lỗi lại, lặp vô hạn (vòng lặp tin độc), tốn CPU và chặn các sự kiện phía sau. `requeue: false` bỏ tin (hoặc chuyển sang dead-letter exchange nếu có cấu hình) để xử lý riêng.

### Gợi ý mở rộng – Submission.Api cập nhật `Processing → Graded`

Không để worker gọi API. Thay vào đó, Submission.Api tự trở thành **một subscriber nữa**: thêm một `BackgroundService` có hàng đợi bền riêng (ví dụ `edusubmit.submission-api.submission-graded`) bind `submission.graded` vào cùng exchange; khi nhận sự kiện thì cập nhật `SubmissionStore` thành `Graded`. Worker vẫn không biết API tồn tại.
