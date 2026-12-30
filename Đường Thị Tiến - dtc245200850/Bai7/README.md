# Bài 7 – Event-Driven và Pub/Sub với RabbitMQ (PI 7.2 – 7.3)

## Thông tin sinh viên
- **Họ tên:** Đường Thị Tiến
- **MSSV:** `dtc245200850`
- **RabbitMQ Node:** `rabbit@rmq-dtc245200850`
- **Tiền tố mã sự kiện (Phần 2):** `EVT-0850-xxxxxx`
- **Dãy mã bài nộp (Phần 3):** `85001`, `85002`, ... (`0850 × 100 + 1`)

## Cấu trúc thư mục
```text
Bai7/
├── PubSubDemo/                      # Phần 2: một bên phát, nhiều bên nhận theo topic exchange
├── EventDrivenNotificationSystem/   # Phần 3 + Phần 5: EduSubmit 7.3 + Analytics.Worker (BT1) + JSONL log (BT3)
├── anh/                             # B1..B7, PT1, PT2a/b, PT3, PT4a/b
└── README.md                        # Báo cáo, minh chứng, phá thử PT1-PT4 và giải thích Phần 5
```

---

## 1. Minh chứng chạy được (B1 – B6)

### B1 – RabbitMQ mang MSSV (`rabbit@rmq-dtc245200850`)
Khởi chạy container bằng lệnh:
```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200850 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```
![B1](anh/B1.png)

### B2 – PubSubDemo: 4 cửa sổ chạy song song (`order.*` nhận 3, `user.*` nhận 2, `#` nhận 5)
Cùng một sự kiện (ví dụ `EVT-0850-de9154`) xuất hiện ở cả `order.*` và `#` với **cùng `EventId`**: mỗi subscriber có hàng đợi riêng nên nhận **bản sao**, không tranh nhau như hàng đợi công việc ở Bài 6.
![B2](anh/B2.png)

### B3 – RabbitMQ Management: Exchange `demo.events` (topic, durable) và bảng Bindings 3 dòng
Hiển thị đủ 3 binding (`demo.subscriber.hash` → `#`, `demo.subscriber.order.star` → `order.*`, `demo.subscriber.user.star` → `user.*`) cùng `Cluster rabbit@rmq-dtc245200850` ở góc phải trên.
![B3](anh/B3.png)

### B4 – EduSubmit 7.3: luồng end-to-end 4 tiến trình qua RabbitMQ + SignalR
`Submission.RealtimeClient` nối SignalR tới `Notification.Api` (5300), nộp bài qua `Submission.Api` (5200) nhận `202 Processing` với mã `85001`, `Grading.Worker` chấm 2 giây rồi phát `submission.graded`, `Notification.Api` nhận và đẩy SignalR xuống đúng nhóm `submission:85001` (`score=8`).
![B4](anh/B4.png)

### B5 – RabbitMQ Management: Tab Connections mang MSSV
Thấy đủ kết nối `Grading.Worker-dtc245200850`, `Notification.Api-dtc245200850` (`running`) và `Cluster rabbit@rmq-dtc245200850`.
![B5](anh/B5.png)

### B6 – Kiểm thử REST Client (`requests.http` đủ ca 1–8 và ca 9 negotiate)
- Ca 1 (`GET /` API): `200 OK` (`Submission.Api (Bai 7) [dtc245200850] dang chay.`)
- Ca 2 (`GET /` Notification): `200 OK` (`"student":"dtc245200850"`)
- Ca 3 (`POST /api/submissions`): `202 Accepted` (`submissionId: 85001`, `status: "Processing"`)
- Ca 4 (`GET /api/submissions/85001`): `200 OK` (`status: "Processing"` – kết quả đi theo sự kiện, không quay về API)
- Ca 5 (`GET /api/submissions/85001/notifications` sau ~2s): `200 OK` (`status: "Graded"`, `score: 8`)
- Ca 6 (`GET .../99999/notifications`): `404 Not Found`
- Ca 7 (`GET /api/submissions/99999`): `404 Not Found`
- Ca 8 (`POST` JSON hỏng): `400 Bad Request`
- Ca 9 (`POST /hubs/submissions/negotiate?negotiateVersion=1`): `200 OK` (có `connectionId` và 3 transport)

![B6](anh/B6.png)

---

## 2. Phần 4 – Phá thử PT1 – PT4

### PT1 – Phân biệt wildcard `*` và `#` với routing key 3 cấp (`order.created.v2`)
- **Thao tác:** Trong `PubSubDemo`, chạy song song hai subscriber `order.*` và `order.#`, sau đó chạy `dotnet run --project src/EventPublisher -- order.created.v2`.
- **Dự đoán:** Chỉ cửa sổ `order.#` nhận được sự kiện `order.created.v2`, còn cửa sổ `order.*` không nhận được gì.
- **Kết quả thật:**
  - `EventPublisher` phát `EVT-0850-416c0a key=order.created.v2`.
  - Cửa sổ `order.*` (`demo.subscriber.order.star`): **không in dòng `Nhan` nào**.
  - Cửa sổ `order.#` (`demo.subscriber.order.hash`): **in 1 dòng `Nhan: EVT-0850-416c0a [order.created.v2] v1.0 - Su kien order.created.v2 #1`**.
- **Giải thích:** Routing key `order.created.v2` gồm **3 từ** ngăn cách bởi dấu chấm (`order`, `created`, `v2`), tức là có **2 từ** đứng sau `order.`. Trong RabbitMQ topic exchange, ký tự `*` chỉ khớp **đúng 1 từ**, nên `order.*` chỉ khớp các khóa 2 cấp như `order.created` mà không khớp `order.created.v2`. Ngược lại, `#` khớp **0 hoặc nhiều từ**, nên `order.#` khớp được toàn bộ phần `created.v2` phía sau `order.`.
- **Ảnh minh chứng:**

![PT1](anh/PT1.png)

---

### PT2 – Hàng đợi bền (`durable: true`) khi `Notification.Api` tắt giữa chừng
- **Thao tác:** Trong `EduSubmit 7.3`, tắt `Notification.Api` bằng `Ctrl+C` (giữ `Submission.Api` và `Grading.Worker` chạy), gửi ca 3 (`POST /api/submissions`) **2 lần** (`85001` và `85002`), kiểm tra tab **Queues** và cửa sổ worker; sau đó bật lại `Notification.Api`.
- **Dự đoán:** `Grading.Worker` vẫn chấm xong 2 bài bình thường mà không báo lỗi; 2 sự kiện `submission.graded` được giữ an toàn trong hàng đợi `edusubmit.notifications.submission-graded` (`Ready = 2`). Khi bật lại `Notification.Api`, dịch vụ sẽ tự động nhận và xử lý ngay cả 2 sự kiện còn tồn.
- **Kết quả thật:**
  - `Grading.Worker` chấm xong `85001` và `85002` bình thường, **không có lỗi nào**.
  - Tab **Queues** hiển thị `edusubmit.notifications.submission-graded` (Feature `D` – durable) có **`Ready = 2`, `Unacked = 0`, `Total = 2`** (không có consumer đang lắng nghe).
  - Ngay khi khởi động lại `Notification.Api`, cửa sổ log lập tức in nhận đủ cả hai sự kiện `submission 85001 score=8` và `submission 85002 score=8`.
- **Giải thích:** Worker chỉ phát sự kiện lên topic exchange `edusubmit.submission.events` và không gọi trực tiếp `Notification.Api`, nên khi `Notification.Api` tắt thì worker hoàn toàn không bị ảnh hưởng (loose coupling). Khác với ca **P4-3** ở Phần 2 (sự kiện bị mất hẳn vì chưa có hàng đợi nào bind vào exchange), ở đây `Notification.Api` đã khai báo hàng đợi bền (`durable: true, exclusive: false, autoDelete: false`) và bind sẵn từ trước, nên dù tiến trình tắt thì hàng đợi vẫn tồn tại trên RabbitMQ để gom tin chờ; khi dịch vụ bật lại sẽ xử lý tiếp không mất dữ liệu.
- **Ảnh minh chứng:**
  - `PT2a`: Tab **Queues** (`Ready = 2`) và cửa sổ `Grading.Worker` khi `Notification.Api` đang tắt:

![PT2a](anh/PT2a.png)

  - `PT2b`: Cửa sổ `Notification.Api` ngay khi vừa bật lại (nhận trọn 2 sự kiện tồn):

![PT2b](anh/PT2b.png)

---

### PT3 – Gõ lệch routing key (`"submission.grade"` thiếu chữ `d`)
- **Thao tác:** Sửa tạm trong `Grading.Worker/Program.cs` dòng `routingKey` khi publish từ `MessagingNames.SubmissionGradedRoutingKey` thành `"submission.grade"` (thiếu chữ `d`), chạy lại worker cùng API + Notification, rồi chạy `Submission.RealtimeClient` (chụp xong đã sửa lại đúng hằng số `MessagingNames.SubmissionGradedRoutingKey`).
- **Dự đoán:** `Grading.Worker` vẫn chấm bài và in log phát sự kiện bình thường (không báo lỗi), nhưng `Notification.Api` không nhận được sự kiện nên máy khách chờ hết 15 giây sẽ báo quá thời gian.
- **Kết quả thật:**
  - `Grading.Worker` in `[dtc245200850] [10:41:56] Da cham submission 85001: score=8. Da phat event submission.graded.` — **không có bất kỳ dòng lỗi hay exception nào**.
  - `Notification.Api` không nhận được tin nào.
  - `Submission.RealtimeClient` sau 15 giây in `[dtc245200850] Qua thoi gian cho thong bao SubmissionGraded.`.
- **Giải thích:** Vì `BasicPublishAsync` dùng `mandatory: false`, khi RabbitMQ nhận tin có routing key `"submission.grade"` không khớp với binding `"submission.graded"` của `Notification.Api`, broker **lặng lẽ loại bỏ (drop)** tin đó mà không báo lỗi về publisher. Điều này cho thấy rủi ro "mất tin im lặng" trong kiến trúc pub/sub nếu gõ tay chuỗi routing key thay vì dùng chung hằng số trong hợp đồng `EduSubmit.Contracts`.
- **Ảnh minh chứng:**

![PT3](anh/PT3.png)

---

### PT4 – Chống xử lý trùng (Idempotency) khi RabbitMQ giao lại tin
- **Thao tác:** Trong `PubSubDemo`, bật subscriber `order.*` rồi chạy `dotnet run --project src/EventPublisher -- dup` (gửi cùng 1 `EventId` hai lần). Sau đó comment khối `if (!processedIds.TryAdd(evt.EventId, 0)) { ... }` trong `EventSubscriber/Program.cs`, chạy lại subscriber và phát `-- dup` lần thứ hai (chụp xong đã bỏ comment lại).
- **Dự đoán:** Khi bật khối chống trùng, cùng một `EventId` chỉ được xử lý 1 lần (`Nhan`), lần 2 bị bỏ qua (`Bo qua trung lap`). Khi comment khối chống trùng, cùng một `EventId` sẽ bị xử lý đủ cả 2 lần.
- **Kết quả thật:**
  - **Lần 1 (`PT4a`, có khối chống trùng):** `EVT-0850-4f2c14` được in `Nhan` đúng 1 lần (`Thanh toan don hang (lan 1)`), lần 2 in `Bo qua trung lap: EVT-0850-4f2c14`.
  - **Lần 2 (`PT4b`, đã comment khối):** `EVT-0850-f3f1db` được in `Nhan` **2 lần** (`lan 1` và `lan 2 - TRUNG`).
- **Giải thích:** RabbitMQ đảm bảo giao tin **ít nhất một lần (at-least-once)** — nếu mạng chập chờn hoặc consumer sập trước khi `ack`, cùng một sự kiện có thể được giao lại. Nếu không có cơ chế idempotency kiểm tra `EventId`, trong hệ thống thật việc xử lý trùng một sự kiện `"order.paid"` ("đã thanh toán") sẽ gây hậu quả nghiêm trọng như: **trừ tiền khách hàng 2 lần, tạo 2 đơn giao hàng, trừ kho 2 lần, hoặc gửi email/hóa đơn trùng lặp**.
- **Ảnh minh chứng:**
  - `PT4a` (có khối chống trùng):

![PT4a](anh/PT4a.png)

  - `PT4b` (đã comment khối chống trùng):

![PT4b](anh/PT4b.png)

---

## 3. Phần 5 – Bài tập (BT1, BT3 và Thảo luận mở rộng)

### BT1 (cộng điểm) – Thêm dịch vụ thứ ba `Analytics.Worker` (ảnh `B7`)
- **Cách cài đặt (không sửa `Grading.Worker` và `Notification.Api`):**
  1. Bổ sung vào `EduSubmit.Contracts/Messages.cs`: hằng `SubmissionReceivedRoutingKey = "submission.received"`, `AnalyticsQueue = "edusubmit.analytics.submission-events"`, và record `SubmissionReceivedEvent`.
  2. Trong `Submission.Api/Program.cs`: sau khi đẩy job vào `edusubmit.grading.jobs`, phát thêm sự kiện `submission.received` lên exchange `edusubmit.submission.events` (API vẫn không biết dịch vụ nào đang nghe).
  3. Tạo project console mới `src/Analytics.Worker`: dùng `ClientProvidedName = $"Analytics.Worker-{StudentInfo.Mssv}"`, khai báo hàng đợi bền riêng `edusubmit.analytics.submission-events`, bind 2 routing key (`submission.received` và `submission.graded`), đếm riêng số bài đã nhận và số bài đã chấm theo `eventArgs.RoutingKey`.
- **Ảnh minh chứng `B7.png`** (in đủ `submission.received` và `submission.graded` với mã bài `85001`, `85002`):

![B7](anh/B7.png)

### BT3 – Ghi nhật ký thông báo (`notifications.jsonl`) trong `Notification.Api`
- **Cách cài đặt:** Trong `RabbitMqGradedEventSubscriber` của `Notification.Api/Program.cs`, mỗi khi nhận được `SubmissionGradedEvent`, dịch vụ dùng `File.AppendAllTextAsync("notifications.jsonl", json + Environment.NewLine, stoppingToken)` (có khóa `SemaphoreSlim` để tránh xung đột ghi đồng thời) để lưu mỗi sự kiện thành một dòng JSON Lines; nếu ghi tệp xảy ra ngoại lệ thì log lỗi và gọi `BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false)`.
- **Mẫu dòng nhật ký thực tế đã ghi trong `src/Notification.Api/notifications.jsonl`:**
  ```json
  {"SubmissionId":85001,"AssignmentId":1,"StudentId":"dtc245200850","Score":8,"Status":"Graded","GradedAt":"2026-12-23T03:48:09.6879052+00:00"}
  ```
- **Trả lời câu hỏi – Vì sao không để `requeue: true` khi ghi tệp bị lỗi?**
  - Nếu đặt `requeue: true`, RabbitMQ sẽ đẩy tin quay lại đầu hàng đợi và giao lại **ngay lập tức** cho consumer. Khi lỗi ghi tệp là lỗi mang tính kéo dài (hết dung lượng ổ đĩa, thiếu quyền ghi, đường dẫn bị khóa hoặc không tồn tại), tin đó sẽ liên tục thất bại → requeue → giao lại tạo thành **vòng lặp tin độc vô hạn (poison message loop)**, làm nghẽn toàn bộ hàng đợi, tiêu tốn CPU/I/O và làm tràn log.
  - Do đó nên dùng `requeue: false` (trong hệ thống thực tế kết hợp thêm **Dead-Letter Exchange / DLQ** để chứa tin lỗi cho quản trị viên kiểm tra và phát lại sau khi đã khắc phục sự cố ổ đĩa/quyền ghi).

### Gợi ý mở rộng (thảo luận E6-5) – Cập nhật trạng thái `Processing` → `Graded` ở `Submission.Api` mà không để worker gọi API
- Để giữ kiến trúc **tách lỏng (event-driven)** mà `Grading.Worker` không cần gọi HTTP/gRPC ngược về `Submission.Api`, chính `Submission.Api` sẽ đóng thêm vai trò là một **subscriber** lắng nghe sự kiện `submission.graded`:
  1. Thêm một `BackgroundService` (tương tự `RabbitMqGradedEventSubscriber`) đăng ký bằng `AddHostedService<...>()` trong `Submission.Api`.
  2. Dịch vụ nền này khai báo một **hàng đợi bền riêng** cho `Submission.Api` (ví dụ `edusubmit.submissions.status-updater`) và bind vào cùng topic exchange `edusubmit.submission.events` với routing key `submission.graded`.
  3. Khi nhận được `SubmissionGradedEvent`, `BackgroundService` gọi phương thức cập nhật (ví dụ `store.MarkGraded(evt.SubmissionId, evt.Score)`) trên `SubmissionStore` (singleton / CSDL) để chuyển trạng thái bài nộp từ `"Processing"` sang `"Graded"`, sau đó `BasicAckAsync`.
- Nhờ vậy, khi người dùng gọi `GET /api/submissions/{id}` ở `Submission.Api` sẽ thấy trạng thái đã chuyển thành `"Graded"`, trong khi `Grading.Worker` vẫn hoàn toàn không biết tới `Submission.Api` hay `Notification.Api`.
