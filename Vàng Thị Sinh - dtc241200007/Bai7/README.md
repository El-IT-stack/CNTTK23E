# Bài 7 – Event-driven và Pub/Sub với RabbitMQ

- **Họ và tên:** Vàng Thị Sinh
- **Mã sinh viên:** `dtc241200007` (4 số cuối: `0007` → mã sự kiện `EVT-0007-xxxxxx`, mã bài nộp bắt đầu từ `701`, `702`, …)
- **Môi trường thực hiện:** Windows, `.NET 10.0.403`, **RabbitMQ `4.4.2` + Erlang `29.2`** cài trực tiếp dưới dạng Windows Service (thay thế Docker Desktop)
- **Trang quản trị RabbitMQ:** `http://localhost:15672` (`guest` / `guest`), Node: `rabbit@DESKTOP-4B8E2OS`

---

## 1. Cấu trúc thư mục

```text
Vàng Thị Sinh - dtc241200007\Bai7\
├── PubSubDemo\                        # Phần 2 – Pub/Sub topic exchange demo.events (P1–P7)
│   ├── PubSubDemo.slnx
│   └── src\
│       ├── EventContracts\            # StudentInfo.cs, EventContracts.cs
│       ├── EventPublisher\            # Phát sự kiện (all / dup / v2 / routing key bất kỳ)
│       └── EventSubscriber\           # Hàng đợi riêng + bind pattern + chống xử lý trùng
├── EventDrivenNotificationSystem\     # Phần 3 + Phần 5 – EduSubmit 7.3 (E1–E9, BT1, BT3)
│   ├── EventDrivenNotificationSystem.slnx
│   ├── requests.http                  # 8 ca kiểm thử REST + ca 9 SignalR negotiate
│   └── src\
│       ├── EduSubmit.Contracts\       # StudentInfo.cs, Messages.cs
│       ├── Submission.Api\            # Cổng 5200: nhận bài -> đẩy job + phát submission.received
│       ├── Grading.Worker\            # Nhận job -> chấm -> phát submission.graded
│       ├── Notification.Api\          # Cổng 5300: nghe submission.graded -> ghi notifications.jsonl + đẩy SignalR
│       ├── Submission.RealtimeClient\ # Máy khách console: nộp bài REST, chờ kết quả qua SignalR
│       └── Analytics.Worker\          # BT1: dịch vụ thứ ba thống kê số bài nhận & số bài chấm
├── anh\                               # Ảnh minh chứng B1–B7, PT1–PT4
└── README.md                          # Báo cáo kiểm thử, phá thử và bài tập
```

---

## 2. Hướng dẫn chạy (RabbitMQ cài trực tiếp trên Windows, không dùng Docker)

### Bước 0 – Kiểm tra dịch vụ RabbitMQ

```powershell
# Kiểm tra dịch vụ RabbitMQ đang chạy
Get-Service RabbitMQ

# Nếu chưa chạy, mở PowerShell (Administrator) và chạy:
Start-Service RabbitMQ

# Mở trang quản trị RabbitMQ:
# http://localhost:15672  (guest / guest)
```

### Phần 2 – `PubSubDemo` (4 cửa sổ Split Terminal trong `Bai7\PubSubDemo`)

```powershell
dotnet build

# Cửa sổ 1: Subscriber order.*
dotnet run --project src/EventSubscriber -- "order.*"

# Cửa sổ 2: Subscriber user.*
dotnet run --project src/EventSubscriber -- "user.*"

# Cửa sổ 3: Subscriber #
dotnet run --project src/EventSubscriber -- "#"

# Cửa sổ 4: Publisher (phát đủ 5 sự kiện)
dotnet run --project src/EventPublisher

# Các chế độ phát bổ sung (Bước 7 & PT1/PT4):
dotnet run --project src/EventPublisher -- dup
dotnet run --project src/EventPublisher -- v2
dotnet run --project src/EventPublisher -- order.created.v2
dotnet run --project src/EventPublisher -- order.created 3
```

### Phần 3 & Phần 5 – `EventDrivenNotificationSystem` (trong `Bai7\EventDrivenNotificationSystem`)

```powershell
dotnet build

# Cửa sổ 1: Submission.Api (cổng 5200)
dotnet run --project src/Submission.Api

# Cửa sổ 2: Notification.Api (cổng 5300)
dotnet run --project src/Notification.Api

# Cửa sổ 3: Grading.Worker
dotnet run --project src/Grading.Worker

# Cửa sổ 4 (tuỳ chọn cho BT1): Analytics.Worker
dotnet run --project src/Analytics.Worker

# Cửa sổ 5: Submission.RealtimeClient (máy khách console)
dotnet run --project src/Submission.RealtimeClient
```

---

## 3. Bảng tổng hợp kết quả kiểm thử (Phần 1–3)

| Phần | Mã ca | Nội dung kiểm thử | Kết quả thực tế trên máy (`dtc241200007`) | Trạng thái |
| :--- | :--- | :--- | :--- | :--- |
| Chuẩn bị | `P0-1`, `P0-2` | RabbitMQ chạy & trang quản trị `15672` | RabbitMQ 4.4.2 / Erlang 29.2 (`rabbit@DESKTOP-4B8E2OS`), chỉ có các exchange mặc định `amq.*` và `(AMQP default)` | ĐẠT |
| PubSubDemo | `P1-1`, `P1-2` | Tạo solution & 3 project | `dotnet build` 0 Warning, 0 Error; `PubSubDemo.slnx` có 3 `<Project>` | ĐẠT |
| PubSubDemo | `P2-1`..`P2-3` | Hợp đồng sự kiện & MSSV | `[dtc241200007] Exchange se dung: demo.events`, `So routing key: 5`, `EVT-0007-ebb314` | ĐẠT |
| PubSubDemo | `P3-1`..`P3-3` | Khai báo topic exchange | `demo.events` (`type=topic`, `durable=True`), connection `EventPublisher-dtc241200007` | ĐẠT |
| PubSubDemo | `P4-1`..`P4-3` | Phát 5 sự kiện khi chưa có subscriber | 5 dòng `Da phat EVT-0007-...`, 0 hàng đợi `demo.*` → tin không được giữ lại vì exchange không lưu tin | ĐẠT |
| PubSubDemo | `P5-1`..`P5-4` | Tạo hàng đợi riêng + bind (chưa nhận) | Exchange `demo.events` có binding `order.*` & `#`, tin được chép sang từng hàng đợi; đóng subscriber thì hàng đợi `autoDelete` tự xóa | ĐẠT |
| PubSubDemo | `P6-1`..`P6-5` | 3 subscriber nhận tin và ack | `order.*` nhận 3, `user.*` nhận 2, `#` nhận đủ 5 (cùng `EventId` ở bản sao); tab Exchanges → `demo.events` có 3 binding | ĐẠT |
| PubSubDemo | `P7-1`..`P7-3` | Chống trùng (`dup`), `v2`, khóa `exclusive` | `dup`: lần 1 `Nhan`, lần 2 `Bo qua trung lap: EVT-0007-dc4558`; `v2`: đọc bình thường `v2.0` (bỏ qua trường `Priority`); mở 2 cửa sổ `order.*`: lỗi `405 RESOURCE_LOCKED` | ĐẠT |
| EduSubmit | `E1-1`, `E1-2` | Tạo solution & 5 project, cổng `5200`/`5300` | `dotnet build` 0 Error; `EventDrivenNotificationSystem.slnx` đủ 5 project | ĐẠT |
| EduSubmit | `E2-1` | Hợp đồng chung & MSSV | `StudentInfo.SubmissionIdBase = 700` → bài nộp bắt đầu `701`; build 0 Error | ĐẠT |
| EduSubmit | `E3-1`..`E3-6` | `Submission.Api` cổng 5200 | Ca 1 `200`, Ca 3 `202` (`submissionId: 701`), Ca 4 `200 Processing`, Ca 7 `404`, Ca 8 `400`; `edusubmit.grading.jobs` có `ready=1, consumers=0` | ĐẠT |
| EduSubmit | `E4-1`..`E4-3` | `Grading.Worker` chấm bài tồn | Nhận ngay bài `701`: `Da cham submission 701: score=8`; hàng đợi `edusubmit.grading.jobs` về `ready=0, unacked=0` | ĐẠT |
| EduSubmit | `E5-1`..`E5-4` | Worker phát `submission.graded` | Exchange `edusubmit.submission.events` (`type=topic`, `durable=True`), 0 binding khi chưa bật `Notification.Api` | ĐẠT |
| EduSubmit | `E6-1`..`E6-7` | `Notification.Api` nhận sự kiện | Ca 2 `200`, Ca 5 ngay lập tức `404`, sau 3 giây Ca 5 trả `200 Graded score=8`, Ca 4 ở `Submission.Api` vẫn `Processing` | ĐẠT |
| EduSubmit | `E7-1`..`E7-3` | Thêm SignalR hub `/hubs/submissions` | Negotiate trả `200` (có `connectionId` và 3 transport: WebSockets, ServerSentEvents, LongPolling); GET trực tiếp trả `400` | ĐẠT |
| EduSubmit | `E8-1`..`E8-3` | Luồng đầu-cuối SignalR | Nộp `701` lúc `09:26:38` → nhận `SignalR: submission 701 da cham xong, score=8` lúc `09:26:40` (sau 2 giây); Connections có `Grading.Worker-dtc241200007` & `Notification.Api-dtc241200007` | ĐẠT |
| EduSubmit | `E9` | Đủ 8 ca (+ ca 9) trong `requests.http` | Ca 1 (`200`), Ca 2 (`200`), Ca 3 (`202`), Ca 4 (`200 Processing`), Ca 5 (`200 Graded`), Ca 6 (`404`), Ca 7 (`404`), Ca 8 (`400`), Ca 9 (`200`) | ĐẠT |

---

## 4. Phá thử PT1–PT4

### PT1 – Phân biệt wildcard `*` và `#` với routing key 3 cấp (`order.created.v2`)

1. **Dự đoán trước khi chạy:**
   - Khi phát sự kiện có routing key 3 từ `order.created.v2`:
     - Subscriber `order.*` sẽ **không nhận được** tin.
     - Subscriber `order.#` sẽ **nhận được** tin.
2. **Thao tác & Ảnh minh chứng:**
   - Chạy hai subscriber `order.*` và `order.#`, sau đó chạy `dotnet run --project src/EventPublisher -- order.created.v2`.
   - Ảnh minh chứng: ![PT1 - Wildcard order.* và order.#](anh/PT1.png)
3. **Kết quả thực tế:**
   - Publisher phát: `[dtc241200007] [09:10:06] Da phat EVT-0007-6c4382 key=order.created.v2 (164 byte)`.
   - Cửa sổ `order.*`: **không in** dòng `Nhan` nào cho `order.created.v2`.
   - Cửa sổ `order.#`: in `[dtc241200007] [09:10:06] Nhan: EVT-0007-6c4382 [order.created.v2] v1.0 - Su kien order.created.v2 #1`.
4. **Giải thích vì sao:**
   - Trong Topic Exchange của RabbitMQ, các từ trong routing key được phân tách bởi dấu chấm (`.`). Routing key `order.created.v2` gồm **3 từ** (`order`, `created`, `v2`).
   - Ký tự `*` chỉ khớp **đúng 1 từ** sau `order.`, nên mẫu `order.*` chỉ khớp các routing key đúng 2 từ (như `order.created`, `order.paid`), không khớp `order.created.v2`.
   - Ký tự `#` khớp **0 hoặc nhiều từ**, nên mẫu `order.#` khớp cả 2 từ lẫn 3 từ trở lên (`order.created.v2`).

---

### PT2 – Tắt `Notification.Api`, gửi bài nộp 2 lần, rồi bật lại (hàng đợi bền `durable`)

1. **Dự đoán trước khi chạy:**
   - Khi tắt `Notification.Api`, `Submission.Api` và `Grading.Worker` vẫn hoạt động bình thường không báo lỗi.
   - Hai sự kiện `submission.graded` không bị mất mà nằm chờ (`Ready = 2`, `Consumers = 0`) trong hàng đợi bền `edusubmit.notifications.submission-graded`.
   - Khi bật lại `Notification.Api`, dịch vụ sẽ lập tức nhận và xử lý đủ 2 sự kiện tồn đọng.
2. **Thao tác & Ảnh minh chứng:**
   - Dừng `Notification.Api`, gửi ca 3 (`POST /api/submissions`) hai lần (`701`, `702`), mở tab **Queues** xem trạng thái, rồi khởi động lại `Notification.Api`.
   - Ảnh `PT2a`: ![PT2a - Hàng đợi notifications Ready=2 khi tắt Notification.Api](anh/PT2a.png)
   - Ảnh `PT2b`: ![PT2b - Notification.Api bật lại và nhận đủ 2 sự kiện tồn](anh/PT2b.png)
3. **Kết quả thực tế:**
   - `Grading.Worker` chấm và phát sự kiện bình thường, **không có bất kỳ dòng lỗi nào**:
     - `[dtc241200007] [09:32:15] Da cham submission 701: score=8. Da phat event submission.graded.`
     - `[dtc241200007] [09:32:17] Da cham submission 702: score=8. Da phat event submission.graded.`
   - Trên tab **Queues**, hàng đợi `edusubmit.notifications.submission-graded` (`Features: D`) hiển thị **`Ready = 2`, `Unacked = 0`, `Total = 2`**, `Consumers = 0`.
   - Ngay khi bật lại `Notification.Api`, log lập tức in đủ 2 sự kiện tồn đọng:
     - `[dtc241200007] Nhan event submission.graded: submission 701 score=8 -> da gui SignalR nhom submission:701`
     - `[dtc241200007] Nhan event submission.graded: submission 702 score=8 -> da gui SignalR nhom submission:702`
4. **Giải thích vì sao:**
   - Khác với `P4-3` (phát khi chưa có hàng đợi nào bind vào exchange → sự kiện bị bỏ mất hẳn) và `PubSubDemo` (dùng hàng đợi tạm `exclusive: true, autoDelete: true`), ở `EduSubmit 7.3`, `Notification.Api` khai báo hàng đợi riêng **bền** (`durable: true, exclusive: false, autoDelete: false`) và đã bind sẵn vào exchange `edusubmit.submission.events`.
   - Vì vậy khi `Notification.Api` tạm tắt, hàng đợi và binding vẫn tồn tại trong RabbitMQ để gom các sự kiện đến; nhờ đó `Grading.Worker` hoàn toàn không phụ thuộc vào việc `Notification.Api` có đang sống hay không (loose coupling / chịu lỗi độc lập).

---

### PT3 – Sửa sai routing key ở `Grading.Worker` (`"submission.grade"` thiếu chữ `d`)

1. **Dự đoán trước khi chạy:**
   - `Grading.Worker` vẫn chấm bài và gọi `BasicPublishAsync` thành công, **không ném lỗi** nào.
   - `Notification.Api` không nhận được sự kiện do binding của nó là `submission.graded` (không khớp `submission.grade`).
   - Máy khách `Submission.RealtimeClient` sẽ chờ hết 15 giây rồi báo `Qua thoi gian cho thong bao SubmissionGraded.`.
2. **Thao tác & Ảnh minh chứng:**
   - Sửa tạm `routingKey` trong `Grading.Worker/Program.cs` thành `"submission.grade"`, chạy lại worker và `Submission.RealtimeClient`, sau khi chụp ảnh thì khôi phục lại `MessagingNames.SubmissionGradedRoutingKey`.
   - Ảnh minh chứng: ![PT3 - Sai routing key dẫn đến mất sự kiện im lặng](anh/PT3.png)
3. **Kết quả thực tế:**
   - Cửa sổ `Grading.Worker`: in `[dtc241200007] [09:34:07] Da cham submission 701: score=8. Da phat event submission.graded.` — **không có lỗi nào**.
   - Cửa sổ `Submission.RealtimeClient`:
     - `[dtc241200007] [09:34:05] Da nop submission 701, status=Processing`
     - `[dtc241200007] Dang theo doi submission:701, cho toi da 15 giay...`
     - `[dtc241200007] Qua thoi gian cho thong bao SubmissionGraded.`
4. **Giải thích vì sao:**
   - Publisher gọi `BasicPublishAsync` với `mandatory: false`. Trong RabbitMQ, khi một tin nhắn gửi vào exchange nhưng **không khớp với bất kỳ binding nào**, broker sẽ **âm thầm loại bỏ (drop)** tin nhắn đó mà không trả lỗi về cho publisher.
   - Đây là lý do thực tế phải định nghĩa tập trung tên exchange và routing key trong project hợp đồng chung (`EduSubmit.Contracts/Messages.cs`) thay vì gõ chuỗi cứng (magic string) rải rác ở từng dịch vụ.

---

### PT4 – Chống xử lý trùng lặp (`Idempotency`) với chế độ `-- dup`

1. **Dự đoán trước khi chạy:**
   - **PT4a (có khối `if (!processedIds.TryAdd(...))`)**: Khi phát `-- dup` (2 tin cùng `EventId`), subscriber chỉ xử lý (`Nhan`) lần đầu, lần thứ hai in `Bo qua trung lap` và vẫn `ack`.
   - **PT4b (đã comment bỏ khối chống trùng)**: Subscriber sẽ xử lý (`Nhan`) **cả 2 lần** cho cùng một `EventId`.
2. **Thao tác & Ảnh minh chứng:**
   - Chạy `EventSubscriber -- "order.*"` và `EventPublisher -- dup` khi có khối chống trùng (`PT4a`), sau đó comment khối chống trùng, chạy lại (`PT4b`), rồi bỏ comment khôi phục code.
   - Ảnh `PT4a`: ![PT4a - Có chống xử lý trùng lặp](anh/PT4a.png)
   - Ảnh `PT4b`: ![PT4b - Không có chống xử lý trùng lặp](anh/PT4b.png)
3. **Kết quả thực tế:**
   - **PT4a (có khối chống trùng):**
     - `[dtc241200007] [09:10:01] Nhan: EVT-0007-dc4558 [order.paid] v1.0 - Thanh toan don hang (lan 1)`
     - `[dtc241200007] [09:10:01] Bo qua trung lap: EVT-0007-dc4558`
   - **PT4b (bỏ khối chống trùng):**
     - `[dtc241200007] [09:34:32] Nhan: EVT-0007-55fcfc [order.paid] v1.0 - Thanh toan don hang (lan 1)`
     - `[dtc241200007] [09:34:32] Nhan: EVT-0007-55fcfc [order.paid] v1.0 - Thanh toan don hang (lan 2 - TRUNG)`
4. **Giải thích vì sao:**
   - RabbitMQ đảm bảo ngữ nghĩa giao tin **ít nhất một lần (at-least-once delivery)**: nếu mạng chập chờn hoặc consumer sập trước khi kịp gửi `ack`, broker sẽ giao lại cùng một tin nhắn.
   - Do đó bên nhận bắt buộc phải thiết kế **idempotent** (dựa trên `EventId` duy nhất). Trong hệ thống thực tế, nếu xử lý trùng hai lần sự kiện `order.paid` ("đã thanh toán"), hệ thống có thể **trừ tiền 2 lần**, **xuất kho / giao hàng 2 lần**, hoặc **cộng trùng điểm thưởng / gửi 2 hóa đơn**, gây thất thoát tài chính và sai lệch dữ liệu. Lưu ý rằng khi phát hiện tin trùng vẫn phải gọi `BasicAckAsync` để RabbitMQ xóa tin khỏi hàng đợi thay vì giao lại mãi.

---

## 5. Bài tập mở rộng (Phần 5)

### BT1 – `Analytics.Worker` (dịch vụ thứ ba, không sửa `Grading.Worker` và `Notification.Api`)

- Đã bổ sung `SubmissionReceivedRoutingKey = "submission.received"`, `AnalyticsQueue = "edusubmit.analytics.submission-events"`, record `SubmissionReceivedEvent` trong `EduSubmit.Contracts/Messages.cs`.
- `Submission.Api` sau khi đẩy job vào `edusubmit.grading.jobs` sẽ phát thêm sự kiện `submission.received` lên exchange `edusubmit.submission.events` (API vẫn không hề biết `Analytics.Worker` hay `Notification.Api`).
- Tạo mới project `src/Analytics.Worker` với `ClientProvidedName = $"Analytics.Worker-{StudentInfo.Mssv}"`, hàng đợi bền riêng `edusubmit.analytics.submission-events` bind hai routing key `submission.received` và `submission.graded`.
- Kết quả chạy thực tế:

```text
[dtc241200007] Analytics.Worker dang nghe submission.received + submission.graded
[dtc241200007] Nhan Ctrl+C de dung.
[dtc241200007] [09:30:03] submission.received {"SubmissionId":701,"AssignmentId":1,"StudentId":"dtc241200007","ReceivedAt":"2026-12-23T02:30:03.3889721+00:00"}
[dtc241200007]            Thong ke: da nhan 1 bai, da cham 0 bai
[dtc241200007] [09:30:05] submission.graded   {"SubmissionId":701,"AssignmentId":1,"StudentId":"dtc241200007","Score":8,"Status":"Graded","GradedAt":"2026-12-23T02:30:05.9298506+00:00"}
[dtc241200007]            Thong ke: da nhan 1 bai, da cham 1 bai
```

- Ảnh minh chứng `B7`: ![B7 - Analytics.Worker thống kê bài nhận và bài chấm](anh/B7.png)

### BT3 – Ghi nhật ký thông báo `notifications.jsonl` trong `Notification.Api`

- Đã bổ sung cơ chế ghi mỗi sự kiện `SubmissionGradedEvent` nhận được thành một dòng JSON vào tệp `notifications.jsonl` bằng `File.AppendAllTextAsync` (đồng bộ ghi an toàn với `SemaphoreSlim`).
- Ví dụ dòng đã ghi thực tế:
  ```json
  {"SubmissionId":701,"AssignmentId":1,"StudentId":"dtc241200007","Score":8,"Status":"Graded","GradedAt":"2026-12-23T02:31:33.173477+00:00"}
  ```
- **Trả lời câu hỏi BT3: Vì sao khi ghi tệp lỗi không để `requeue: true`?**
  - Nếu đặt `requeue: true`, RabbitMQ sẽ lập tức đẩy lại đúng tin nhắn bị lỗi vào đầu hàng đợi và giao lại ngay cho `Notification.Api`. Khi nguyên nhân lỗi mang tính kéo dài (hết dung lượng đĩa, thiếu quyền ghi file, đường dẫn hỏng hoặc dữ liệu gây ngoại lệ), consumer sẽ liên tục nhận → lỗi → `nack(requeue: true)` → nhận lại tạo thành **vòng lặp vô hạn (infinite retry / poison message loop)**, chiếm dụng 100% CPU/log và làm tắc nghẽn toàn bộ các sự kiện hợp lệ phía sau.
  - Dùng `requeue: false` (kết hợp Dead Letter Exchange – DLX trong hệ thống thật) giúp loại bỏ tin lỗi khỏi luồng chính để các sự kiện khác tiếp tục được xử lý, đồng thời có thể kiểm tra và xử lý lại sau từ hàng đợi thư chết.

### Gợi ý mở rộng (thảo luận E6-5) – Cập nhật trạng thái `Processing -> Graded` ở `Submission.Api` mà không để Worker gọi HTTP về API

- Trong kiến trúc Event-driven / Pub-Sub, `Grading.Worker` **không cần biết** `Submission.Api` hay gọi ngược HTTP `PUT/PATCH`.
- Thay vào đó, bản thân `Submission.Api` sẽ thêm một `BackgroundService` (tương tự `Notification.Api`) tự khai báo **một hàng đợi bền riêng** (ví dụ `edusubmit.submissions.status-updater`) và **bind** vào cùng exchange `edusubmit.submission.events` với routing key `submission.graded`.
- Khi `Grading.Worker` phát sự kiện `submission.graded`, cả `Notification.Api`, `Analytics.Worker` và `Submission.Api` đều nhận được bản sao độc lập: `Submission.Api` tự cập nhật `SubmissionStore` từ `"Processing"` sang `"Graded"` (kèm `Score`), giúp `GET /api/submissions/{id}` trả về trạng thái mới nhất mà vẫn giữ hoàn toàn sự tách rời (decoupling) giữa các dịch vụ.

---

## 6. Danh mục ảnh minh chứng (`Bai7\anh\`)

| Tên ảnh | Nội dung theo giáo trình | Ghi chú |
| :--- | :--- | :--- |
| `B1.png` | Trang Overview RabbitMQ Management (`http://localhost:15672`) | Đã chụp từ RabbitMQ 4.4.2 |
| `B2.png` | 4 cửa sổ Split Terminal `PubSubDemo`: publisher + `order.*` (3) + `user.*` (2) + `#` (5) | Chụp từ VS Code / Terminal |
| `B3.png` | Tab Exchanges → `demo.events` → bảng Bindings 3 dòng (`#`, `order.*`, `user.*`) | Đã chụp từ RabbitMQ 4.4.2 |
| `B4.png` | 4 cửa sổ `EduSubmit 7.3`: Submission.Api, Notification.Api, Grading.Worker, RealtimeClient | Chụp từ VS Code / Terminal |
| `B5.png` | Tab Connections: `Grading.Worker-dtc241200007` & `Notification.Api-dtc241200007` | Đã chụp từ RabbitMQ 4.4.2 |
| `B6.png` | VS Code: `requests.http` bên trái, phản hồi ca 5 (`200`, `"status":"Graded"`) bên phải | Chụp từ VS Code REST Client |
| `B7.png` | Cửa sổ `Analytics.Worker` in đủ `submission.received` và `submission.graded` (BT1 cộng điểm) | Chụp từ VS Code / Terminal |
| `PT1.png` | 3 cửa sổ: publisher (`order.created.v2`), `order.*`, `order.#` | Chụp từ VS Code / Terminal |
| `PT2a.png` | Tab Queues: `edusubmit.notifications.submission-graded` (`Ready = 2`, `Consumers = 0`) | Đã chụp từ RabbitMQ 4.4.2 |
| `PT2b.png` | Cửa sổ `Notification.Api` vừa bật lại nhận 2 sự kiện tồn đọng | Chụp từ VS Code / Terminal |
| `PT3.png` | Code sửa tạm `"submission.grade"` + cửa sổ worker + cửa sổ máy khách hết giờ 15s | Chụp từ VS Code / Terminal |
| `PT4a.png` | Chạy `-- dup` khi có khối chống trùng (`Nhan` + `Bo qua trung lap`) | Chụp từ VS Code / Terminal |
| `PT4b.png` | Chạy `-- dup` khi đã comment khối chống trùng (`Nhan` 2 lần cùng `EventId`) | Chụp từ VS Code / Terminal |

![B1 - RabbitMQ Management Overview](anh/B1.png)
![B3 - Exchange demo.events Bindings](anh/B3.png)
![B5 - RabbitMQ Connections mang MSSV dtc241200007](anh/B5.png)
