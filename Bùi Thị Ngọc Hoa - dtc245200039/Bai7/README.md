# Bài 7 – Event-driven và Pub/Sub với RabbitMQ (PI 7.2 – 7.3)

## Thông tin sinh viên
- **Họ và tên:** Bùi Thị Ngọc Hoa
- **Mã sinh viên (MSSV):** `dtc245200039`
- **Tên node RabbitMQ:** `rabbit@rmq-dtc245200039`
- **Tiền tố mã sự kiện (PubSubDemo):** `EVT-0039-...`
- **Mã bài nộp bắt đầu (EduSubmit 7.3):** `3901` (`0039 × 100 + 1`)
- **Mã commit code (`git rev-parse --short HEAD`):** `02f6807`
- **Môi trường:** .NET `10.0.403`, RabbitMQ `3.13.7` (`rabbitmq:3-management`), Docker Desktop, Windows PowerShell.

---

## 1. Bảng bằng chứng chạy đúng (`B1` – `B7`)
*(Tất cả ảnh định dạng PNG, dung lượng ≤ 215 KB < 1 MB, đặt trong `anh/` và khớp kết quả chạy thật trên máy).*

| Mã ảnh | Phần / Bước | Thao tác & Kết quả đạt được | Ảnh |
|---|---|---|---|
| **B1** | Bước 0 – RabbitMQ mang MSSV | Chạy `docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200039 ...`, mở `http://localhost:15672` tab **Overview** thấy `rabbit@rmq-dtc245200039` góc phải trên. | ![B1](anh/B1.png) |
| **B2** | Phần 2 – PubSubDemo Bước 6 | Chạy 4 cửa sổ: `order.*` nhận **3**, `user.*` nhận **2**, `#` nhận **5** (cùng `EventId` dạng `EVT-0039-...`), publisher phát 5 sự kiện. | ![B2](anh/B2.png) |
| **B3** | Phần 2 – RabbitMQ Bindings | Tab **Exchanges → `demo.events` → Bindings** đủ 3 dòng (`#`, `order.*`, `user.*`), rõ `rabbit@rmq-dtc245200039`. | ![B3](anh/B3.png) |
| **B4** | Phần 3 – EduSubmit 7.3 Bước 8 | Chạy 4 cửa sổ (`Submission.Api :5200`, `Notification.Api :5300`, `Grading.Worker`, `Submission.RealtimeClient`): nộp `3901` lúc `09:36:08`, nhận SignalR `score=8` lúc `09:36:10`. | ![B4](anh/B4.png) |
| **B5** | Phần 3 – RabbitMQ Connections | Tab **Connections** hiện rõ `Grading.Worker-dtc245200039`, `Notification.Api-dtc245200039` và `rabbit@rmq-dtc245200039`. | ![B5](anh/B5.png) |
| **B6** | Phần 3 – `requests.http` Bước 9 | VS Code: `requests.http` bên trái (`@id = 3901`, `studentId = dtc245200039`), phản hồi Ca 5 bên phải `200 OK`, `"status": "Graded"`, `"score": 8`. | ![B6](anh/B6.png) |
| **B7** | Phần 5 – BT1 (cộng điểm) | `Analytics.Worker` tự bind `submission.received` + `submission.graded`, đếm và in đủ `Thong ke: da nhan 2 bai, da cham 2 bai` với mã bài `3901`, `3902` mà **không sửa** `Grading.Worker` và `Notification.Api`. | ![B7](anh/B7.png) |

---

## 2. Bảng kiểm thử `requests.http` (8 ca chính + Ca 9 SignalR negotiate)

| Ca | Yêu cầu | Mong đợi | Kết quả thực tế | Đánh giá |
|---|---|---|---|---|
| 1 | `GET http://localhost:5200/` | `200`, có MSSV | `200 OK` – `Submission.Api (Bai 7) [dtc245200039] dang chay.` | ĐẠT |
| 2 | `GET http://localhost:5300/` | `200`, có MSSV | `200 OK` – `{"service":"Notification.Api","student":"dtc245200039","status":"running"}` | ĐẠT |
| 3 | `POST /api/submissions` | `202 Processing` | `202 Accepted`, `Location: /api/submissions/3902`, `status: "Processing"` | ĐẠT |
| 4 | `GET /api/submissions/3901` | `200 Processing` | `200 OK` – `{"submissionId":3901,"status":"Processing"}` | ĐẠT |
| 5 | `GET /api/submissions/3901/notifications` | `200 Graded + score` | `200 OK` – `{"submissionId":3901,"studentId":"dtc245200039","score":8,"status":"Graded",...}` | ĐẠT |
| 6 | `GET /api/submissions/99999/notifications` | `404` | `404 Not Found` | ĐẠT |
| 7 | `GET /api/submissions/99999` | `404` | `404 Not Found` | ĐẠT |
| 8 | `POST /api/submissions` (JSON hỏng) | `400` | `400 Bad Request` | ĐẠT |
| 9 | `POST /hubs/submissions/negotiate?negotiateVersion=1` | `200` + `connectionId` | `200 OK`, có `connectionId` và 3 transport (`WebSockets`, `ServerSentEvents`, `LongPolling`) | ĐẠT |

---

## 3. Bảng 4 ca phá thử (`PT1` – `PT4`)

| Ca | Thao tác | Dự đoán (trước khi chạy) | Kết quả thực tế | Giải thích vì sao | Ảnh |
|---|---|---|---|---|---|
| **PT1** | `PubSubDemo`: chạy `order.*` và `order.#`, phát `-- order.created.v2` (routing key 3 cấp). | `order.*` không nhận được tin; `order.#` nhận được 1 tin. | Publisher phát `EVT-0039-9b17f1 key=order.created.v2`. Cửa sổ `order.*` nhận **0** tin; cửa sổ `order.#` in `Nhan: EVT-0039-9b17f1 [order.created.v2]`. | Trong Topic Exchange, các từ tách bằng dấu `.`. Ký tự `*` chỉ khớp **đúng 1 từ** nên `order.*` chỉ khớp khóa 2 cấp; ký tự `#` khớp **0 hoặc nhiều từ** nên `order.#` khớp cả khóa 3 cấp `order.created.v2`. | ![PT1](anh/PT1.png) |
| **PT2** | `EduSubmit`: Ctrl+C `Notification.Api`, gửi Ca 3 hai lần, xem tab **Queues** (`PT2a`); sau đó bật lại `Notification.Api` (`PT2b`). | `Grading.Worker` vẫn chấm bình thường không lỗi; 2 sự kiện nằm chờ trong hàng đợi bền `edusubmit.notifications.submission-graded` (`Ready 2, Consumers 0`); bật lại `Notification.Api` sẽ nhận ngay cả 2. | `Grading.Worker` chấm và phát sự kiện cho `3901` và `3902` không lỗi. Tab **Queues** hiện `Features: D`, `Consumers: 0`, `Ready: 2`. Khi bật lại `Notification.Api`, dịch vụ lập tức nhận và xử lý đủ cả `3901` và `3902`. | Khác **P4-3** (chưa từng có hàng đợi nào bind nên tin mất hẳn), `Notification.Api` tạo **hàng đợi bền** (`durable: true, exclusive: false, autoDelete: false`) đã bind sẵn vào exchange. Khi dịch vụ tắt, hàng đợi vẫn tồn tại và giữ sự kiện chờ đến khi dịch vụ chạy lại (tách lỏng & chịu lỗi tạm thời). | ![PT2a](anh/PT2a.png)<br>![PT2b](anh/PT2b.png) |
| **PT3** | Sửa tạm `Grading.Worker`: `routingKey: "submission.grade"` (thiếu chữ `d`), chạy lại worker và chạy máy khách `Submission.RealtimeClient`. *(Chụp xong sửa lại đúng).* | `Grading.Worker` không báo lỗi; `Notification.Api` không nhận được sự kiện; máy khách chờ hết 15 giây rồi báo quá thời gian. | Worker vẫn in `Da cham submission 3901: score=8. Da phat event submission.graded.` mà không có lỗi nào. Máy khách sau 15 giây in `Qua thoi gian cho thong bao SubmissionGraded.`. | Với `mandatory: false`, RabbitMQ **âm thầm bỏ qua** tin có routing key không khớp binding nào (`"submission.grade"` ≠ `"submission.graded"`) và không báo lỗi về publisher. Vì vậy phải đặt tên exchange và routing key dùng chung trong `EduSubmit.Contracts/Messages.cs`. | ![PT3](anh/PT3.png) |
| **PT4** | `PubSubDemo`: chạy `order.*`, phát `-- dup` khi **có** khối `if (!processedIds.TryAdd(...))` (`PT4a`); sau đó **comment** cả khối, chạy lại và phát `-- dup` (`PT4b`). *(Chụp xong bỏ comment).* | `PT4a`: xử lý lần 1, bỏ qua trùng lặp ở lần 2. `PT4b`: xử lý trùng cả 2 lần cùng `EventId`. | `PT4a`: `EVT-0039-6e41c9` in `Nhan` lần 1 rồi `Bo qua trung lap: EVT-0039-6e41c9` lần 2. `PT4b`: `EVT-0039-ec1970` in `Nhan` **cả 2 lần** (`lan 1` và `lan 2 - TRUNG`). | RabbitMQ giao tin **ít nhất một lần (at-least-once)** nên có thể giao lại khi mạng chập chờn hoặc consumer sập trước khi ack. Nếu thiếu chống trùng (idempotency) theo `EventId`, trong hệ thống thật việc xử lý 2 lần sự kiện `"đã thanh toán"` sẽ gây trừ tiền 2 lần, tạo 2 đơn giao hàng hoặc sai lệch doanh thu. | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |

---

## 4. Bài tập nâng cao (BT1, BT3) & Thảo luận mở rộng

### BT1 (cộng điểm) – `Analytics.Worker`
- Bổ sung vào `EduSubmit.Contracts/Messages.cs`: `SubmissionReceivedRoutingKey = "submission.received"`, `AnalyticsQueue = "edusubmit.analytics.submission-events"`, record `SubmissionReceivedEvent`.
- Cập nhật `Submission.Api`: sau khi đẩy job vào `edusubmit.grading.jobs`, phát thêm sự kiện `submission.received` lên exchange `edusubmit.submission.events`.
- Tạo project `src/Analytics.Worker`, khai báo hàng đợi bền riêng và bind 2 routing key `submission.received` và `submission.graded`, đếm và in thống kê thực tế (ảnh **B7** ở bảng 1).

### BT3 – Ghi nhật ký thông báo `notifications.jsonl`
- Đã cài đặt trong `Notification.Api/Program.cs`: mỗi sự kiện `submission.graded` nhận được sẽ được ghi thêm 1 dòng JSON vào `notifications.jsonl` bằng `File.AppendAllTextAsync(...)`; nếu ghi tệp bị lỗi sẽ gọi `BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false)`.
- **Vì sao không để `requeue: true` khi ghi tệp bị lỗi?**
  - Nếu `requeue: true`, RabbitMQ sẽ trả tin đó về ngay đầu hàng đợi và giao lại liên tục. Khi lỗi ghi tệp vẫn tồn tại (đĩa đầy, thiếu quyền ghi, tệp bị khóa), consumer sẽ rơi vào **vòng lặp tin độc (poison message loop)** — nhận → lỗi → requeue vô hạn, làm nghẽn hàng đợi và tốn tài nguyên CPU/log. Dùng `requeue: false` (kết hợp Dead Letter Exchange – DLX trong hệ thống thật) giúp cô lập tin lỗi an toàn.

### Thảo luận mở rộng – Đổi trạng thái `Processing → Graded` ở `Submission.Api` mà không để worker gọi API
- Cho chính **`Submission.Api` đăng ký làm một subscriber** mới (dùng `BackgroundService` với hàng đợi bền riêng, ví dụ `edusubmit.submissions.status-updater`, bind `submission.graded` vào exchange `edusubmit.submission.events`). Khi nhận `SubmissionGradedEvent`, dịch vụ nền cập nhật trạng thái trong `SubmissionStore` từ `"Processing"` sang `"Graded"`. Kiến trúc vẫn giữ hoàn toàn tách lỏng: `Grading.Worker` không hề biết tới `Submission.Api`, `Notification.Api` hay `Analytics.Worker`.

---

## 5. Lịch sử Git commit (`≥ 8 commit` theo Phụ lục 2)
Repo đã được khởi tạo và chia thành **10 commit** rõ ràng theo từng bước thực hiện (`B0`, `P1–P7`, `E1–E9`, `BT1`, `PT + README`):
```text
Bai7 - B0: doi MSSV dtc245200039, bat RabbitMQ rmq-dtc245200039
Bai7 - P1-P2: tao solution PubSubDemo, EventContracts va MSSV
Bai7 - P3-P5: EventPublisher va EventSubscriber bind topic exchange
Bai7 - P6-P7: PubSubDemo nhan tin, chong trung va anh B2, B3
Bai7 - E1-E2: tao solution EventDrivenNotificationSystem va EduSubmit.Contracts
Bai7 - E3-E5: Submission.Api (5200) va Grading.Worker phat su kien
Bai7 - E6-E7: Notification.Api (5300) nhan su kien, SignalR hub va BT3
Bai7 - E8-E9: Submission.RealtimeClient va requests.http 8 ca
Bai7 - BT1: them Analytics.Worker thong ke su kien
Bai7 - PT: anh pha thu PT1-PT4 va README bao cao day du
```

---

## 6. Nhật ký ảnh các bước thực hiện Phần 2 (`PubSubDemo` Bước 2 – Bước 7)
*(Chi tiết từng bước có thể xem thêm tại [PubSubDemo/README.md](PubSubDemo/README.md)).*

| Bước | Mô tả | Ảnh |
|---|---|---|
| **Bước 2** | Hợp đồng sự kiện & MSSV (`dtc245200039`, `EVT-0039-...`) | ![Bước 2](PubSubDemo/images/buoc2.png) |
| **Bước 3** | Publisher kết nối RabbitMQ và khai báo exchange `demo.events` | ![Bước 3](PubSubDemo/images/buoc3.png) |
| **Bước 4** | Publisher phát 5 sự kiện (chưa có subscriber) | ![Bước 4](PubSubDemo/images/buoc4.png) |
| **Bước 5** | Subscriber tạo hàng đợi riêng & bind (`order.*`, `#`, chưa nhận tin) | ![Bước 5](PubSubDemo/images/buoc5.png) |
| **Bước 6 (1)** | 4 cửa sổ terminal nhận tin & ack (3 / 2 / 5) | ![Bước 6-1](PubSubDemo/images/buoc6-1.png) |
| **Bước 6 (2)** | RabbitMQ `Exchanges → demo.events → Bindings` (3 dòng) | ![Bước 6-2](PubSubDemo/images/buoc6-2.png) |
| **Bước 7** | Chống xử lý trùng (`-- dup`), tương thích tiến (`-- v2`), khóa `exclusive` | ![Bước 7](PubSubDemo/images/buoc7-1.png) |

