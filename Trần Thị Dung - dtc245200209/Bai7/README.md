# Bài 7 – Event-driven và Pub/Sub với RabbitMQ (PI 7.2 – 7.3)

## Thông tin sinh viên
- **Họ và tên:** Trần Thị Dung
- **MSSV:** `dtc245200209`
- **4 chữ số cuối MSSV:** `0209`
- **Tiền tố mã sự kiện (`PubSubDemo`):** `EVT-0209-<6 ký tự>`
- **Mã bài nộp (`EduSubmit 7.3`):** bắt đầu từ `20901` (`0209 × 100 + 1`)
- **Hostname RabbitMQ:** `rmq-dtc245200209` (node `rabbit@rmq-dtc245200209`)
- **Môi trường chạy thực tế:** .NET `10.0.403`, RabbitMQ `3.13.7` (`rabbitmq:3-management`), Docker Desktop trên Windows.

---

## Cấu trúc thư mục

```text
Bai 7/
├── PubSubDemo/                                  # Phần 2 – Pub/Sub cơ bản (7 bước)
│   ├── PubSubDemo.slnx
│   └── src/
│       ├── EventContracts/                      # StudentInfo.cs, EventContracts.cs
│       ├── EventPublisher/                      # Chế độ: all, dup, v2, <routingKey> [count]
│       └── EventSubscriber/                     # Hàng đợi riêng, bind pattern, chống trùng (Idempotency)
├── EventDrivenNotificationSystem/               # Phần 3 + Phần 5 – EduSubmit 7.3
│   ├── EventDrivenNotificationSystem.slnx
│   ├── requests.http                            # Đủ 8 ca REST Client + Ca 9 negotiate SignalR
│   ├── notifications.jsonl                      # Nhật ký sự kiện dạng JSON Lines (BT3)
│   └── src/
│       ├── EduSubmit.Contracts/                 # StudentInfo.cs, Messages.cs (job + event + BT1)
│       ├── Submission.Api/                      # Cổng 5200 – nhận bài, đẩy job, phát submission.received
│       ├── Grading.Worker/                      # Nhận job, chấm bài, phát submission.graded
│       ├── Notification.Api/                    # Cổng 5300 – nghe sự kiện, lưu kho, ghi JSONL (BT3), đẩy SignalR
│       ├── Submission.RealtimeClient/           # Nộp bài qua REST, theo dõi nhóm SignalR
│       └── Analytics.Worker/                    # Dịch vụ thứ 3 đếm bài nhận & bài chấm (BT1)
├── anh/                                         # Thư mục lưu ảnh chụp B1–B7, PT1–PT4b
└── README.md
```

---

## Hướng dẫn khởi chạy nhanh

### 1. Bật RabbitMQ mang MSSV
```powershell
docker rm -f edusubmit-rabbitmq
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200209 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```
Trang quản trị: `http://localhost:15672` (tài khoản `guest` / `guest`), góc phải trên hiển thị `rabbit@rmq-dtc245200209`.

### 2. Chạy Phần 2 – `PubSubDemo` (trong thư mục `PubSubDemo/`)
```powershell
dotnet build
# Mở 4 cửa sổ terminal (Split Terminal):
dotnet run --project src/EventSubscriber -- "order.*"     # Cửa sổ 1
dotnet run --project src/EventSubscriber -- "user.*"      # Cửa sổ 2
dotnet run --project src/EventSubscriber -- "#"           # Cửa sổ 3
dotnet run --project src/EventPublisher                   # Cửa sổ 4 (hoặc -- dup | -- v2 | -- order.created.v2)
```

### 3. Chạy Phần 3 + BT1 – `EventDrivenNotificationSystem` (trong thư mục `EventDrivenNotificationSystem/`)
```powershell
dotnet build
# Mở các cửa sổ terminal riêng:
dotnet run --project src/Submission.Api                   # Cổng 5200
dotnet run --project src/Notification.Api                 # Cổng 5300
dotnet run --project src/Grading.Worker                   # Chấm bài & phát submission.graded
dotnet run --project src/Analytics.Worker                 # BT1: thống kê submission.received + submission.graded
dotnet run --project src/Submission.RealtimeClient        # Máy khách nộp bài & chờ SignalR
```
Hoặc mở `EventDrivenNotificationSystem/requests.http` trong VS Code (cài extension **REST Client**) và bấm **Send Request** từ Ca 1 đến Ca 9.

---

## Tổng hợp kết quả kiểm thử thực tế

### Phần 1 & Phần 2 – Chuẩn bị và `PubSubDemo`

| Mã ca | Nội dung kiểm tra | Mong đợi | Kết quả thực tế | Trạng thái |
| :--- | :--- | :--- | :--- | :---: |
| **P0-1** | Trang Overview RabbitMQ | `rabbit@rmq-dtc245200209` | `"node": "rabbit@rmq-dtc245200209"`, RabbitMQ `3.13.7` | **ĐẠT** |
| **P0-2** | Tab Exchanges ban đầu | Chỉ có các exchange mặc định (`7` exchange) | `exchanges: 7` (chỉ có `amq.*` và `(AMQP default)`) | **ĐẠT** |
| **P1-1..2** | Build `PubSubDemo` & `.slnx` | 0 lỗi, 3 `<Project Path=...>` | `0 Warning(s) 0 Error(s)`, đủ 3 project | **ĐẠT** |
| **P2-1..3** | `StudentInfo` & `EventContracts` | In `[dtc245200209]`, 5 key, `EVT-0209-...` | `[dtc245200209] Exchange se dung: demo.events`, `So routing key: 5`, `EVT-0209-b345a4` | **ĐẠT** |
| **P6-1..3** | 3 subscriber `order.*`, `user.*`, `#` | Nhận lần lượt 3 / 2 / 5 sự kiện | `order.*` nhận 3 (`created`, `paid`, `shipped`), `user.*` nhận 2 (`registered`, `updated`), `#` nhận đủ 5 | **ĐẠT** |
| **P6-4** | Bản sao cùng `EventId` | Cùng mã `EVT-0209-...` ở cả `order.*` và `#` | `EVT-0209-c95a2b`, `EVT-0209-29f8b4`, `EVT-0209-8166e2` khớp hệt nhau giữa `order.*` và `#` | **ĐẠT** |
| **P6-5** | Bindings của `demo.events` | 3 binding: `#`, `order.*`, `user.*` | `demo.subscriber.hash (#)`, `demo.subscriber.order.star (order.*)`, `demo.subscriber.user.star (user.*)` | **ĐẠT** |
| **P7-1** | Chống trùng (`-- dup`) | Lần 1 `Nhan`, lần 2 `Bo qua trung lap` cùng mã | Lần 1 `Nhan: EVT-0209-b17195 [order.paid] v1.0`, lần 2 `Bo qua trung lap: EVT-0209-b17195` | **ĐẠT** |
| **P7-2** | Tương thích tiến (`-- v2`) | Subscriber cũ vẫn đọc được `v2.0` có thêm `Priority` | `Nhan: EVT-0209-5fceae [order.created] v2.0 - Don hang moi (phien ban 2.0, co Priority)` | **ĐẠT** |
| **P7-3** | Bật thêm subscriber `order.*` thứ 2 | Lỗi `RESOURCE_LOCKED` do hàng đợi `exclusive: true` | `code=405, RESOURCE_LOCKED - cannot obtain exclusive access to locked queue 'demo.subscriber.order.star'` | **ĐẠT** |

### Phần 3 – `EduSubmit 7.3` và `requests.http`

| Mã ca | Nội dung kiểm tra | Mong đợi | Kết quả thực tế | Trạng thái |
| :--- | :--- | :--- | :--- | :---: |
| **E1–E7** | Build solution & các bước API/Worker/Notification/SignalR | 0 lỗi, 5 project (sau BT1 là 6 project) | `0 Warning(s) 0 Error(s)` ở tất cả các bước | **ĐẠT** |
| **E8-1..2** | Luồng end-to-end `Submission.RealtimeClient` | Nộp `20901`, nhận SignalR sau ~2 giây | `[09:08:46] Da nop submission 20901, status=Processing` → `[09:08:48] SignalR: submission 20901 da cham xong, score=8` | **ĐẠT** |
| **E8-3** | Tab Connections RabbitMQ | Có `Grading.Worker-dtc245200209`, `Notification.Api-dtc245200209` | Có đủ `Grading.Worker-dtc245200209`, `Notification.Api-dtc245200209` và `Analytics.Worker-dtc245200209` | **ĐẠT** |
| **Ca 1** | `GET /` (5200) | `200`, có MSSV | `200 OK` → `Submission.Api (Bai 7) [dtc245200209] dang chay.` | **ĐẠT** |
| **Ca 2** | `GET /` (5300) | `200`, JSON có MSSV | `200 OK` → `{"service":"Notification.Api","student":"dtc245200209","status":"running"}` | **ĐẠT** |
| **Ca 3** | `POST /api/submissions` | `202 Accepted`, `Processing` | `202 Accepted`, `Location: /api/submissions/20902`, `{"submissionId":20902,"status":"Processing",...}` | **ĐẠT** |
| **Ca 4** | `GET /api/submissions/20902` | `200 Processing` | `200 OK` → `{"submissionId":20902,"status":"Processing"}` | **ĐẠT** |
| **Ca 5** | `GET /api/submissions/20902/notifications` (sau 3s) | `200 Graded`, `score=8` | `200 OK` → `{"submissionId":20902,"studentId":"dtc245200209","score":8,"status":"Graded",...}` | **ĐẠT** |
| **Ca 6** | `GET /api/submissions/99999/notifications` | `404 Not Found` | `404 NotFound` | **ĐẠT** |
| **Ca 7** | `GET /api/submissions/99999` | `404 Not Found` | `404 NotFound` | **ĐẠT** |
| **Ca 8** | `POST /api/submissions` (JSON hỏng) | `400 Bad Request` | `400 BadRequest` | **ĐẠT** |
| **Ca 9** | `POST /hubs/submissions/negotiate?negotiateVersion=1` | `200`, có `connectionId` & 3 transport | `200 OK`, có `connectionId`, `WebSockets`, `ServerSentEvents`, `LongPolling` | **ĐẠT** |

---

## Phần 4 – Phá thử PT1–PT4

### PT1 – So sánh wildcard `*` và `#` với routing key 3 cấp (`order.created.v2`)
- **Ảnh minh chứng:** ![PT1](anh/PT1.png)
- **Thao tác:** Trong `PubSubDemo`, chạy song song subscriber `order.*` và `order.#`, sau đó chạy `dotnet run --project src/EventPublisher -- order.created.v2`.
- **1. Dự đoán trước khi chạy:** Cửa sổ `order.#` sẽ nhận được sự kiện `order.created.v2`, còn cửa sổ `order.*` sẽ **không** nhận được gì.
- **2. Kết quả thực tế:**
  - Publisher phát:
    ```text
    [dtc245200209] [09:04:45] Da phat EVT-0209-1c4f6d key=order.created.v2 (164 byte)
    ```
  - Cửa sổ `order.*`: **không in thêm dòng `Nhan` nào**.
  - Cửa sổ `order.#` (và `#`): in đúng sự kiện:
    ```text
    [dtc245200209] [09:04:45] Nhan: EVT-0209-1c4f6d [order.created.v2] v1.0 - Su kien order.created.v2 #1
    ```
- **3. Giải thích:** Routing key `order.created.v2` gồm **3 từ** ngăn cách bởi dấu chấm (`order`, `created`, `v2`). Trong RabbitMQ topic exchange, ký tự `*` chỉ khớp **đúng 1 từ** nên `order.*` chỉ nhận các key có đúng 2 từ (như `order.created`), không khớp `order.created.v2`. Ngược lại, `#` khớp **0 hoặc nhiều từ**, nên `order.#` khớp cả `order`, `order.created`, lẫn `order.created.v2`.

---

### PT2 – Tắt `Notification.Api` khi đang có sự kiện (Hàng đợi bền `durable`)
- **Ảnh minh chứng:** `anh/PT2a.png`, `anh/PT2b.png`
  - ![PT2a](anh/PT2a.png)
  - ![PT2b](anh/PT2b.png)
- **Thao tác:** Dừng `Notification.Api` (`Ctrl+C`), gửi Ca 3 **hai lần** liên tiếp (tạo bài `20903` và `20904`), quan sát `Grading.Worker` và tab **Queues** trên RabbitMQ; sau đó bật lại `Notification.Api`.
- **1. Dự đoán trước khi chạy:** `Grading.Worker` vẫn chấm xong cả hai bài bình thường và không báo lỗi. Hai sự kiện `submission.graded` không bị mất mà nằm chờ trong hàng đợi `edusubmit.notifications.submission-graded` (`Ready = 2`, `Consumers = 0`). Khi bật lại `Notification.Api`, dịch vụ sẽ nhận bù ngay cả hai sự kiện này.
- **2. Kết quả thực tế:**
  - `Grading.Worker` chấm và phát sự kiện hoàn toàn bình thường, không hề có lỗi:
    ```text
    [dtc245200209] [09:08:56] Da cham submission 20903: score=8. Da phat event submission.graded.
    [dtc245200209] [09:08:58] Da cham submission 20904: score=8. Da phat event submission.graded.
    ```
  - Hàng đợi `edusubmit.notifications.submission-graded` vẫn tồn tại với `durable = True`, `consumers = 0` và giữ lại 2 sự kiện chờ.
  - Ngay khi bật lại `Notification.Api`, dịch vụ lập tức nhận và xử lý đủ cả 2 sự kiện tồn đọng:
    ```text
    [dtc245200209] Notification.Api dang nghe event submission.graded
    [dtc245200209] Nhan event submission.graded: submission 20903 score=8 -> da gui SignalR nhom submission:20903
    [dtc245200209] Nhan event submission.graded: submission 20904 score=8 -> da gui SignalR nhom submission:20904
    ```
    Và cả `20903`, `20904` đều được ghi đầy đủ vào `notifications.jsonl`.
- **3. Giải thích:** `Grading.Worker` và `Notification.Api` tách rời nhau qua broker nên worker không biết và không bị ảnh hưởng khi `Notification.Api` sập. Vì hàng đợi `edusubmit.notifications.submission-graded` đã được khai báo **bền** (`durable: true`, `exclusive: false`, `autoDelete: false`) và đã bind sẵn vào exchange từ lần chạy trước, nên khi `Notification.Api` tắt đi, hàng đợi cùng binding vẫn tồn tại để hứng và lưu sự kiện chờ. Điều này khác hoàn toàn với **P4-3** (chưa từng có hàng đợi nào bind vào exchange nên exchange không biết chép đi đâu và bỏ tin mất hẳn).

---

### PT3 – Gõ sai routing key ở `Grading.Worker` (`"submission.grade"` thiếu chữ `d`)
- **Ảnh minh chứng:** ![PT3](anh/PT3.png)
- **Thao tác:** Sửa tạm `routingKey` trong `Grading.Worker/Program.cs` thành `"submission.grade"`, chạy lại worker và chạy `Submission.RealtimeClient` (sau khi test đã sửa lại đúng `MessagingNames.SubmissionGradedRoutingKey`).
- **1. Dự đoán trước khi chạy:** `Grading.Worker` không báo lỗi gì vì chỉ phát tin lên exchange với `mandatory: false`. Tuy nhiên exchange sẽ không khớp được binding `submission.graded` của `Notification.Api`, tin bị hủy thầm lặng nên máy khách `Submission.RealtimeClient` sẽ chờ hết 15 giây rồi báo quá thời gian.
- **2. Kết quả thực tế:**
  - `Grading.Worker` vẫn in bình thường, **không có bất kỳ dòng lỗi nào**:
    ```text
    [dtc245200209] [09:10:56] Da cham submission 20901: score=8. Da phat event submission.graded.
    ```
  - `Notification.Api` chỉ ghi nhận kết nối SignalR theo dõi `submission:20901`, **không hề nhận được sự kiện nào**.
  - `Submission.RealtimeClient` chờ đủ 15 giây rồi timeout:
    ```text
    [dtc245200209] Da ket noi SignalR: http://localhost:5300/hubs/submissions
    [dtc245200209] [09:10:54] Da nop submission 20901, status=Processing
    [dtc245200209] Dang theo doi submission:20901, cho toi da 15 giay...
    [dtc245200209] Qua thoi gian cho thong bao SubmissionGraded.
    ```
- **3. Giải thích:** Trong RabbitMQ, `BasicPublishAsync(..., mandatory: false)` không trả lỗi nếu routing key không khớp bất kỳ binding nào — exchange đơn giản là **bỏ tin thầm lặng (silent drop)**. Lỗi sai chính tả kiểu này rất khó tìm trong hệ thống phân tán; đó là lý do bắt buộc phải đặt tên exchange, routing key thành hằng số dùng chung trong thư viện hợp đồng (`EduSubmit.Contracts/MessagingNames`).

---

### PT4 – Chống xử lý trùng (Idempotency) trong `PubSubDemo`
- **Ảnh minh chứng:** `anh/PT4a.png`, `anh/PT4b.png`
  - ![PT4a](anh/PT4a.png)
  - ![PT4b](anh/PT4b.png)
- **Thao tác:** Chạy `EventSubscriber -- "order.*"` và phát `EventPublisher -- dup` khi **có** khối `if (!processedIds.TryAdd(...))` (PT4a), sau đó tạm comment cả khối chống trùng, chạy lại subscriber và phát `-- dup` lần nữa (PT4b) (sau khi test đã bỏ comment khôi phục lại).
- **1. Dự đoán trước khi chạy:**
  - Lần có khối chống trùng (PT4a): cùng một `EventId` chỉ in `Nhan:` **1 lần**, tin thứ hai in `Bo qua trung lap:` rồi vẫn ack.
  - Lần đã comment khối chống trùng (PT4b): cùng một `EventId` sẽ bị xử lý và in `Nhan:` **2 lần**.
- **2. Kết quả thực tế:**
  - **PT4a (có chống trùng):**
    ```text
    [dtc245200209] [09:04:35] Nhan: EVT-0209-b17195 [order.paid] v1.0 - Thanh toan don hang (lan 1)
    [dtc245200209] [09:04:36] Bo qua trung lap: EVT-0209-b17195
    ```
  - **PT4b (đã comment khối chống trùng):**
    ```text
    [dtc245200209] [09:10:43] Nhan: EVT-0209-c9a113 [order.paid] v1.0 - Thanh toan don hang (lan 1)
    [dtc245200209] [09:10:43] Nhan: EVT-0209-c9a113 [order.paid] v1.0 - Thanh toan don hang (lan 2 - TRUNG)
    ```
- **3. Giải thích:** RabbitMQ đảm bảo giao tin theo ngữ nghĩa **at-least-once (ít nhất một lần)**: nếu mạng chập chờn hoặc subscriber sập sau khi xử lý xong nhưng trước khi kịp gửi `BasicAckAsync`, broker sẽ giao lại đúng tin đó. Trong hệ thống thật, nếu sự kiện `"đã thanh toán"` (`order.paid`) bị xử lý hai lần mà không có idempotency theo `EventId`, hệ thống có thể **trừ tiền khách hai lần, xuất hóa đơn/giao hàng trùng hai lần, trừ kho sai lệch hoặc gửi email/SMS trùng lặp**. Do đó bên nhận bắt buộc kiểm tra `EventId` đã xử lý hay chưa (lưu bền trong CSDL/Redis ở môi trường thật) và **vẫn phải gọi `BasicAckAsync`** khi gặp tin trùng để RabbitMQ xóa tin khỏi hàng đợi.

---

## Phần 5 – Bài tập và câu hỏi mở rộng

### 1. BT1 (cộng điểm, ảnh B7): `Analytics.Worker`
- Đã thêm `SubmissionReceivedRoutingKey = "submission.received"`, `AnalyticsQueue = "edusubmit.analytics.submission-events"` và `SubmissionReceivedEvent` trong `EduSubmit.Contracts/Messages.cs`.
- `Submission.Api` sau khi đẩy job vào `edusubmit.grading.jobs` sẽ phát thêm sự kiện `submission.received` lên cùng exchange `edusubmit.submission.events` (không cần biết dịch vụ nào nghe).
- Tạo mới project `src/Analytics.Worker` với hàng đợi bền riêng `edusubmit.analytics.submission-events`, bind cả `submission.received` và `submission.graded`, `ClientProvidedName = "Analytics.Worker-dtc245200209"`. **Hoàn toàn không sửa `Grading.Worker` và `Notification.Api`** (xem commit `Bai7 - BT1`).
- **Kết quả chạy thực tế:**
  ```text
  [dtc245200209] Analytics.Worker dang nghe submission.received + submission.graded
  [dtc245200209] [09:08:45] submission.received  {"SubmissionId":20901,"AssignmentId":1,"StudentId":"dtc245200209","ReceivedAt":"2026-12-23T02:08:45.8090902+00:00"}
  [dtc245200209]   Thong ke: da nhan 1 bai, da cham 0 bai
  [dtc245200209] [09:08:47] submission.graded  {"SubmissionId":20901,"AssignmentId":1,"StudentId":"dtc245200209","Score":8,"Status":"Graded","GradedAt":"2026-12-23T02:08:47.9750872+00:00"}
  [dtc245200209]   Thong ke: da nhan 1 bai, da cham 1 bai
  ```

### 2. BT3: Ghi nhật ký `notifications.jsonl` và câu hỏi về `requeue: false`
- Trong `Notification.Api/Program.cs`, mỗi sự kiện `submission.graded` nhận được đều được ghi thêm một dòng JSON vào `notifications.jsonl` bằng `File.AppendAllTextAsync` (có khóa `SemaphoreSlim` chống xung đột ghi đồng thời). Nếu ghi tệp gặp ngoại lệ, dịch vụ log lỗi và gọi `BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false)`.
- **Trả lời câu hỏi: Vì sao không để `requeue: true`?**
  - Nếu lỗi ghi tệp là lỗi mang tính bền vững (ví dụ: ổ đĩa đầy, không có quyền ghi thư mục, đường dẫn không hợp lệ, tệp bị khóa cứng), việc đặt `requeue: true` sẽ đẩy ngay thông điệp về lại đầu hàng đợi để RabbitMQ giao lại lập tức → ghi lại lỗi → lại `requeue: true`, tạo ra **vòng lặp vô hạn (poison message loop)** làm tốn CPU/I/O, spam log và làm nghẽn việc xử lý các sự kiện hợp lệ phía sau.
  - Vì vậy phải dùng `requeue: false` để dừng vòng lặp độc hại; trong hệ thống sản phẩm thực tế, ta cấu hình thêm **Dead-Letter Exchange (DLX)** cho hàng đợi để các tin bị `nack(requeue: false)` tự động chuyển sang hàng đợi lỗi (DLQ) giúp vận hành kiểm tra và phát lại sau khi đã khắc phục lỗi đĩa/quyền.

### 3. Gợi ý mở rộng (thảo luận E6-5): Đổi trạng thái `Processing` → `Graded` ở `Submission.Api` mà không để worker gọi API
- **Giải pháp đúng kiến trúc hướng sự kiện (Event-driven):** Cho chính `Submission.Api` đóng thêm vai trò là **một subscriber mới** lắng nghe exchange `edusubmit.submission.events`:
  1. Thêm một `BackgroundService` trong `Submission.Api` (tương tự `RabbitMqGradedEventSubscriber` của `Notification.Api`).
  2. Khai báo một **hàng đợi bền riêng** của `Submission.Api` (ví dụ `edusubmit.submissions.submission-graded`), **không dùng chung hàng đợi** với `Notification.Api` hay `Analytics.Worker` để cả ba dịch vụ đều nhận bản sao sự kiện độc lập.
  3. Bind hàng đợi này vào `edusubmit.submission.events` với routing key `submission.graded`.
  4. Khi nhận được `SubmissionGradedEvent`, `Submission.Api` cập nhật trạng thái trong `SubmissionStore` (hoặc CSDL) từ `"Processing"` sang `"Graded"` (kèm điểm số) rồi `BasicAckAsync`.
- Nhờ cách này, `Grading.Worker` vẫn hoàn toàn không cần biết `Submission.Api` có tồn tại hay chạy ở cổng nào, đảm bảo tính tách rời (loose coupling) và có thể mở rộng thêm bất kỳ dịch vụ nào khác mà không sửa worker.

---

## Danh sách ảnh minh chứng đã chụp trong thư mục `anh/` (13/13 ảnh)

| Tệp ảnh | Nội dung đã chụp |
| :--- | :--- |
| [anh/B1.png](anh/B1.png) | PowerShell đã chạy `docker run ... --hostname rmq-dtc245200209` + trình duyệt trang Overview RabbitMQ thấy `rabbit@rmq-dtc245200209` |
| [anh/B2.png](anh/B2.png) | `PubSubDemo` 4 cửa sổ Split Terminal: Publisher + `order.*` (3 dòng `Nhan`) + `user.*` (2) + `#` (5), có `[dtc245200209]` và `EVT-0209-...` |
| [anh/B3.png](anh/B3.png) | RabbitMQ tab **Exchanges** → `demo.events` → bảng **Bindings** đủ 3 dòng (`#`, `order.*`, `user.*`) và góc phải có `rabbit@rmq-dtc245200209` |
| [anh/B4.png](anh/B4.png) | `EduSubmit` 4 cửa sổ Split Terminal: `Submission.Api`, `Notification.Api`, `Grading.Worker`, `Submission.RealtimeClient` in `SignalR: submission 20901 da cham xong, score=8` |
| [anh/B5.png](anh/B5.png) | RabbitMQ tab **Connections**: thấy `Grading.Worker-dtc245200209`, `Notification.Api-dtc245200209` và `rabbit@rmq-dtc245200209` |
| [anh/B6.png](anh/B6.png) | VS Code: `requests.http` bên trái, phản hồi **Ca 5** (`HTTP/1.1 200 OK`, `"status": "Graded"`, `"submissionId": 20901`, `"score": 8`) bên phải |
| [anh/B7.png](anh/B7.png) | (Cộng điểm BT1) Cửa sổ `Analytics.Worker` in đủ `submission.received` và `submission.graded` với mã bài `20901` và `[dtc245200209]` |
| [anh/PT1.png](anh/PT1.png) | `PubSubDemo` 3 cửa sổ Split Terminal: `order.*` (không nhận), `order.#` (nhận `order.created.v2`), và Publisher (`order.created.v2`) |
| [anh/PT2a.png](anh/PT2a.png) | Cửa sổ `Grading.Worker` (chấm xong không lỗi) + tab **Queues** thấy `edusubmit.notifications.submission-graded` (`D`, `Ready 2`) |
| [anh/PT2b.png](anh/PT2b.png) | Cửa sổ `Notification.Api` vừa bật lại và nhận ngay 2 sự kiện tồn đọng (`20901`, `20902`) |
| [anh/PT3.png](anh/PT3.png) | Dòng code sửa tạm `"submission.grade"` + cửa sổ `Grading.Worker` (không lỗi) + cửa sổ `Submission.RealtimeClient` báo quá thời gian 15 giây |
| [anh/PT4a.png](anh/PT4a.png) | `EventSubscriber order.*` + `EventPublisher -- dup` khi **có** khối chống trùng (`Bo qua trung lap`) |
| [anh/PT4b.png](anh/PT4b.png) | Dòng code đã comment khối chống trùng + `EventSubscriber order.*` + `EventPublisher -- dup` (in `Nhan` 2 lần cùng `EventId`) |
