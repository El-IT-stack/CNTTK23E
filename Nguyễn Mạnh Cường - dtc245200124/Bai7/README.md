# Bài 7 – Event-driven và Pub/Sub với RabbitMQ

- **Họ và tên:** Nguyễn Mạnh Cường
- **MSSV:** `DTC245200124` (dùng trong code/hostname: `dtc245200124`)
- **4 chữ số cuối MSSV:** `0124`
  - Tiền tố `EventId`: `EVT-0124-xxxxxx`
  - Mã bài nộp bắt đầu từ: `12401` (`124 × 100 + 1`)
  - Hostname RabbitMQ: `rmq-dtc245200124` (`rabbit@rmq-dtc245200124`)
- **Môi trường:** .NET `10.0.403`, RabbitMQ `3.13.7` (`rabbitmq:3-management`), `RabbitMQ.Client 7.2.2`, `Microsoft.AspNetCore.SignalR.Client 10.0.15`

---

## Cấu trúc thư mục

```text
Bai7/
├── PubSubDemo/                       # Phần 2: topic exchange demo.events
│   └── src/
│       ├── EventContracts/           # StudentInfo.cs, EventContracts.cs
│       ├── EventPublisher/           # Hỗ trợ all, dup, v2, <routingKey> [count]
│       └── EventSubscriber/          # Hàng đợi riêng + bind + chống trùng (TryAdd)
├── EventDrivenNotificationSystem/    # Phần 3 + Phần 5: EduSubmit 7.3 + BT1 + BT3
│   ├── requests.http                 # Đủ 9 ca kiểm thử (REST Client)
│   └── src/
│       ├── EduSubmit.Contracts/      # StudentInfo.cs, Messages.cs
│       ├── Submission.Api/           # Cổng 5200 (đẩy job + phát submission.received)
│       ├── Grading.Worker/           # Chấm bài + phát submission.graded
│       ├── Notification.Api/         # Cổng 5300 + SignalR hub + notifications.jsonl (BT3)
│       ├── Submission.RealtimeClient/# Nộp bài REST, chờ kết quả qua SignalR
│       └── Analytics.Worker/         # BT1: dịch vụ thứ ba đếm số bài nhận / đã chấm
├── anh/                              # Toàn bộ ảnh minh chứng B1–B7, PT1–PT4b
└── README.md
```

---

## Kết quả kiểm thử từng phần

### 1. Bước 0 – Khởi động RabbitMQ mang MSSV

| Mã | Kiểm tra | Mong đợi | Thực tế | Đánh giá |
|---|---|---|---|---|
| P0-1 | Overview / `/api/overview` | `rabbit@rmq-dtc245200124` | `rabbit@rmq-dtc245200124` | ĐẠT |
| P0-2 | Exchanges mặc định | Chỉ `amq.*` và `(AMQP default)` (7 exchange) | `exchanges: 7`, `queues: 0` | ĐẠT |

![B1](anh/B1.png)

### 2. Phần 2 – PubSubDemo (`P1`–`P7`)

| Mã | Kiểm tra | Mong đợi | Thực tế | Đánh giá |
|---|---|---|---|---|
| P1-1 / P2 | `dotnet build` + `StudentInfo` | `0 Error(s)`, tag `[dtc245200124]` | `0 Warning(s) 0 Error(s)` | ĐẠT |
| P4-1 / P4-2 | Phát 5 sự kiện khi chưa có subscriber | 5 dòng `Da phat`, 0 hàng đợi | 5 dòng `EVT-0124-*`, `Queues: []` (tin bị mất vì exchange không giữ tin) | ĐẠT |
| P6-1 | Subscriber `order.*` | Nhận 3 (`created`, `paid`, `shipped`) | Nhận đúng 3 (`EVT-0124-02bea8`, `16b311`, `78d325`) | ĐẠT |
| P6-2 | Subscriber `user.*` | Nhận 2 (`registered`, `updated`) | Nhận đúng 2 (`EVT-0124-a7b710`, `b7c595`) | ĐẠT |
| P6-3 / P6-4 | Subscriber `#` | Nhận đủ 5 bản sao cùng `EventId` | Đủ 5 dòng, `EventId` khớp hoàn toàn với `order.*` và `user.*` | ĐẠT |
| P6-5 | `demo.events` → Bindings | 3 dòng (`#`, `order.*`, `user.*`) | Đủ 3 dòng trên giao diện RabbitMQ | ĐẠT |
| P7-1 | Phát `-- dup` (có chống trùng) | Lần 1 `Nhan`, lần 2 `Bo qua trung lap` | `Nhan: EVT-0124-3990d3` → `Bo qua trung lap: EVT-0124-3990d3` | ĐẠT |
| P7-2 | Phát `-- v2` (thêm trường `Priority`) | Subscriber cũ vẫn đọc được `v2.0` | `Nhan: EVT-0124-72bcbd [order.created] v2.0 - Don hang moi (phien ban 2.0, co Priority)` | ĐẠT |

![B2](anh/B2.png)

![B3](anh/B3.png)

### 3. Phần 3 – EduSubmit 7.3 (`E1`–`E9`)

| Mã / Ca | Yêu cầu | Mong đợi | Thực tế | Đánh giá |
|---|---|---|---|---|
| E1–E7 | `dotnet build` | `0 Error(s)` | `0 Warning(s) 0 Error(s)` | ĐẠT |
| E8 (B4) | Chạy 4 cửa sổ end-to-end | Client nhận SignalR sau ~2s, mã `12401` | `09:06:33` nộp `12401` → `09:06:35` `SignalR: submission 12401 da cham xong, score=8` | ĐẠT |
| E8-3 (B5) | Tab Connections | `Grading.Worker-dtc245200124`, `Notification.Api-dtc245200124` | Có cả hai trạng thái `running` | ĐẠT |
| Ca 1 | `GET /` (5200) | `200`, có MSSV | `200 OK` – `Submission.Api (Bai 7) [dtc245200124] dang chay.` | ĐẠT |
| Ca 2 | `GET /` (5300) | `200`, có MSSV | `200 OK` – `{"service":"Notification.Api","student":"dtc245200124","status":"running"}` | ĐẠT |
| Ca 3 | `POST /api/submissions` | `202 Processing`, mã `12401` | `202 Accepted` – `{"submissionId":12401,"status":"Processing","statusUrl":"/api/submissions/12401"}` | ĐẠT |
| Ca 4 | `GET /api/submissions/12401` | `200 Processing` | `200 OK` – `{"submissionId":12401,"status":"Processing"}` | ĐẠT |
| Ca 5 | `GET /api/submissions/12401/notifications` | `200 Graded`, `score=8` | `200 OK` – `{"submissionId":12401,"studentId":"dtc245200124","score":8,"status":"Graded",...}` | ĐẠT |
| Ca 6 | `GET /api/submissions/99999/notifications` | `404` | `404 Not Found` | ĐẠT |
| Ca 7 | `GET /api/submissions/99999` | `404` | `404 Not Found` | ĐẠT |
| Ca 8 | `POST /api/submissions` (JSON hỏng) | `400` | `400 Bad Request` | ĐẠT |
| Ca 9 | `POST /hubs/submissions/negotiate?negotiateVersion=1` | `200` + `connectionId` + 3 transports | `200 OK` (`WebSockets`, `ServerSentEvents`, `LongPolling`) | ĐẠT |

![B4](anh/B4.png)

![B5](anh/B5.png)

![B6](anh/B6.png)

---

## Phần 4 – Phá thử PT1–PT4

### PT1 – So sánh wildcard `*` và `#` với `order.created.v2`
- **Dự đoán:** `order.*` sẽ không nhận được `order.created.v2` vì `*` chỉ khớp đúng 1 từ sau `order.`; còn `order.#` sẽ nhận được vì `#` khớp 0 hoặc nhiều từ.
- **Kết quả thật:**
  - `order.*`: **0** tin nhận được.
  - `order.#`: nhận **1** tin `EVT-0124-3f811d [order.created.v2] v1.0 - Su kien order.created.v2 #1`.
- **Giải thích:** Routing key `order.created.v2` có **3 từ** ngăn bởi dấu chấm. Trong topic exchange, `*` chỉ thay thế **đúng 1 từ** nên `order.*` chỉ khớp các khóa 2 từ (`order.created`, `order.paid`, `order.shipped`). Dấu `#` thay thế **0 hoặc nhiều từ**, nên `order.#` khớp cả `order.created.v2`.

![PT1](anh/PT1.png)

### PT2 – Tắt `Notification.Api`, gửi ca 3 hai lần, sau đó bật lại
- **Dự đoán:** `Grading.Worker` vẫn chấm bình thường và không báo lỗi; 2 sự kiện nằm chờ trong hàng đợi bền `edusubmit.notifications.submission-graded` (`Ready: 2`). Khi bật lại `Notification.Api`, nó sẽ nhận ngay cả 2 sự kiện.
- **Kết quả thật:**
  - Khi tắt `Notification.Api`: worker chấm xong `12402` và `12403` bình thường, không có lỗi. Trang Queues hiển thị `edusubmit.notifications.submission-graded` có Features `D` (durable), **`Ready: 2`**, `Consumers: 0`.
  - Khi bật lại `Notification.Api`: in ngay 2 dòng nhận sự kiện `submission 12402 score=8` và `submission 12403 score=8`.
- **Giải thích:** Khác với `P4-3` (exchange chưa có hàng đợi bind nên sự kiện bị mất hẳn), ở đây `Notification.Api` đã khai báo hàng đợi **bền** (`durable: true, exclusive: false, autoDelete: false`) và bind từ trước. Nhờ đó RabbitMQ giữ nguyên hàng đợi cùng 2 sự kiện chờ bên trong dù `Notification.Api` tạm dừng; vừa bật lại là nhận đủ, không mất dữ liệu.

![PT2a](anh/PT2a.png)

![PT2b](anh/PT2b.png)

### PT3 – Sửa tạm `routingKey` thành `"submission.grade"` (thiếu chữ `d`)
- **Dự đoán:** Worker vẫn chấm và in bình thường vì `mandatory: false`; nhưng `Notification.Api` không nhận được gì nên máy khách sẽ chờ hết 15 giây rồi báo timeout.
- **Kết quả thật:**
  - Worker in `[dtc245200124] [09:14:53] Da cham submission 12404: score=8. Da phat event submission.graded.` (không hề báo lỗi!).
  - Máy khách in `[dtc245200124] Qua thoi gian cho thong bao SubmissionGraded.` sau 15 giây.
  - Sau khi chụp đã sửa lại đúng `MessagingNames.SubmissionGradedRoutingKey` (`"submission.graded"`).
- **Giải thích:** Exchange nhận tin và tìm binding khớp `"submission.grade"`, không có hàng đợi nào khớp. Vì `mandatory: false`, RabbitMQ lặng lẽ bỏ tin và không trả lỗi về worker. Đây là rủi ro điển hình của pub/sub: gõ lệch routing key gây mất sự kiện âm thầm, nên luôn phải dùng hằng số chung trong `EduSubmit.Contracts`.

![PT3](anh/PT3.png)

### PT4 – Phát sự kiện trùng (`-- dup`) có và không có khối chống trùng
- **Dự đoán:** Khi có `processedIds.TryAdd`, cùng `EventId` chỉ xử lý 1 lần và lần 2 in `Bo qua trung lap`. Khi comment bỏ khối này, cùng `EventId` sẽ được xử lý 2 lần.
- **Kết quả thật:**
  - **PT4a (có khối chống trùng):** `Nhan: EVT-0124-3990d3 ... (lan 1)` → `Bo qua trung lap: EVT-0124-3990d3`.
  - **PT4b (đã comment khối chống trùng):** `Nhan: EVT-0124-4b3e7d ... (lan 1)` **và** `Nhan: EVT-0124-4b3e7d ... (lan 2 - TRUNG)`.
  - Sau khi chụp đã bỏ comment lại `EventSubscriber/Program.cs`.
- **Giải thích:** RabbitMQ đảm bảo giao tin **at-least-once** nên tin trùng vẫn có thể xảy ra (mạng lỗi hoặc consumer sập trước khi ack). Nếu không có idempotency ở phía nhận, sự kiện "đã thanh toán" có thể bị trừ tiền / cộng điểm / gửi email hai lần. Lưu ý dù bỏ qua tin trùng vẫn phải gọi `BasicAckAsync` để RabbitMQ xóa tin khỏi hàng đợi.

![PT4a](anh/PT4a.png)

![PT4b](anh/PT4b.png)

---

## Phần 5 – Bài tập mở rộng (BT1, BT3 & Thảo luận)

### BT1 (cộng điểm, ảnh B7) – `Analytics.Worker`
- Đã thêm `SubmissionReceivedRoutingKey = "submission.received"`, `AnalyticsQueue = "edusubmit.analytics.submission-events"`, và `SubmissionReceivedEvent` vào [Messages.cs](EventDrivenNotificationSystem/src/EduSubmit.Contracts/Messages.cs).
- Đã cập nhật [Submission.Api/Program.cs](EventDrivenNotificationSystem/src/Submission.Api/Program.cs) phát thêm sự kiện `submission.received` lên exchange `edusubmit.submission.events` (**không sửa** `Grading.Worker`).
- Đã tạo dịch vụ thứ ba [Analytics.Worker/Program.cs](EventDrivenNotificationSystem/src/Analytics.Worker/Program.cs) lắng nghe cả `submission.received` và `submission.graded` trên hàng đợi bền riêng.
- Kết quả chạy thật với bài `12401`:
  - `submission.received {"SubmissionId":12401,...}` → `Thong ke: da nhan 1 bai, da cham 0 bai`
  - `submission.graded {"SubmissionId":12401,...,"Score":10,...}` → `Thong ke: da nhan 1 bai, da cham 1 bai`

### BT3 – Ghi nhật ký `notifications.jsonl`
- Đã thêm `File.AppendAllTextAsync("notifications.jsonl", json + Environment.NewLine, stoppingToken)` vào [Notification.Api/Program.cs](EventDrivenNotificationSystem/src/Notification.Api/Program.cs).
- Nếu ghi tệp lỗi sẽ gọi `BasicNackAsync(..., requeue: false)`.
- **Vì sao không để `requeue: true`?** Vì nếu lỗi mang tính cố định (hết dung lượng đĩa, thiếu quyền ghi, đường dẫn sai), `requeue: true` sẽ khiến RabbitMQ đẩy tin quay lại hàng đợi ngay lập tức và giao lại vô hạn (vòng lặp tin độc / poison message), làm nghẽn CPU/I/O và chặn các tin hợp lệ phía sau.

![B7](anh/B7.png)

### Gợi ý mở rộng (thảo luận E6-5)
- Để `Submission.Api` đổi trạng thái `Processing → Graded` mà **không** để `Grading.Worker` gọi ngược lại API, ta chỉ cần biến `Submission.Api` thành **một subscriber nữa**: thêm một `BackgroundService` khai báo hàng đợi bền riêng (ví dụ `edusubmit.submissions.status-updater`), bind vào `edusubmit.submission.events` với routing key `submission.graded`, rồi cập nhật trạng thái trong `SubmissionStore` (hoặc CSDL) khi nhận sự kiện.
