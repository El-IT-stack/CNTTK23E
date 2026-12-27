# Bài 7 – Event-driven và Pub/Sub với RabbitMQ

- **Họ và tên:** Nguyễn Thị Hồng Nhung
- **MSSV:** `dtc245200413`
- **4 số cuối MSSV:** `0413` (mã sự kiện `EVT-0413-...`, mã bài nộp `41301`, `41302`, ...)
- **Node RabbitMQ:** `rabbit@rmq-dtc245200413`
- **Môi trường:** .NET 10, RabbitMQ 3.13 (`rabbitmq:3-management`), Docker Desktop, SignalR
- **Đường dẫn bài nộp:** `Nguyễn Thị Hồng Nhung - dtc245200413/Bai7/`

---

## 1. Cấu trúc thư mục

```text
Nguyễn Thị Hồng Nhung - dtc245200413/Bai7/
├── PubSubDemo/                       # Phần 2: Một bên phát, nhiều bên nhận
│   ├── PubSubDemo.slnx
│   └── src/
│       ├── EventContracts/
│       ├── EventPublisher/
│       └── EventSubscriber/
├── EventDrivenNotificationSystem/    # Phần 3 + BT1: EduSubmit 7.3
│   ├── EventDrivenNotificationSystem.slnx
│   ├── requests.http                 # Kiểm thử đủ 8 ca
│   └── src/
│       ├── EduSubmit.Contracts/
│       ├── Submission.Api/           # Cổng 5200
│       ├── Grading.Worker/
│       ├── Notification.Api/         # Cổng 5300 (RabbitMQ + SignalR)
│       ├── Submission.RealtimeClient/
│       └── Analytics.Worker/         # BT1: Subscriber thứ 3
├── anh/                              # Ảnh minh chứng B1–B7, PT1–PT4
│   ├── B1.png ... B7.png
│   ├── PT1.png
│   ├── PT2a.png, PT2b.png
│   ├── PT3.png
│   └── PT4a.png, PT4b.png
└── README.md
```

---

## 2. Lệnh chạy

### 2.1. Khởi động RabbitMQ (mang MSSV)
```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200413 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```
- Trang quản trị: `http://localhost:15672` (`guest` / `guest`)
- Góc phải trên trang Overview hiển thị: `rabbit@rmq-dtc245200413`

### 2.2. Phần 2 – PubSubDemo
Mở 4 cửa sổ terminal trong `Bai7\PubSubDemo`:
```powershell
# Terminal 1 - nhận sự kiện đơn hàng (order.*)
dotnet run --project src/EventSubscriber -- "order.*"

# Terminal 2 - nhận sự kiện người dùng (user.*)
dotnet run --project src/EventSubscriber -- "user.*"

# Terminal 3 - nhận mọi sự kiện (#)
dotnet run --project src/EventSubscriber -- "#"

# Terminal 4 - phát 5 sự kiện
dotnet run --project src/EventPublisher
```
Các chế độ phát thử nghiệm khác:
```powershell
dotnet run --project src/EventPublisher -- dup
dotnet run --project src/EventPublisher -- v2
dotnet run --project src/EventPublisher -- order.created.v2
```

### 2.3. Phần 3 + BT1 – EduSubmit 7.3
Mở các cửa sổ terminal trong `Bai7\EventDrivenNotificationSystem`:
```powershell
# Terminal 1 - Submission.Api (cổng 5200)
dotnet run --project src/Submission.Api

# Terminal 2 - Notification.Api (cổng 5300)
dotnet run --project src/Notification.Api

# Terminal 3 - Grading.Worker
dotnet run --project src/Grading.Worker

# Terminal 4 - Analytics.Worker (BT1)
dotnet run --project src/Analytics.Worker

# Terminal 5 - Máy khách nộp bài & chờ thông báo SignalR
dotnet run --project src/Submission.RealtimeClient
```

### 2.4. Kiểm thử API (`requests.http`)
Mở tệp `EventDrivenNotificationSystem\requests.http` trong VS Code (đã cài tiện ích **REST Client**), bấm **Send Request** lần lượt các ca 1–8:
- Ca 1: `GET http://localhost:5200/` → `200 OK`
- Ca 2: `GET http://localhost:5300/` → `200 OK` (có `dtc245200413`)
- Ca 3: `POST http://localhost:5200/api/submissions` → `202 Accepted` (`Processing`, mã bài `41301`)
- Ca 4: `GET http://localhost:5200/api/submissions/41301` → `200 OK` (`Processing`)
- Ca 5: `GET http://localhost:5300/api/submissions/41301/notifications` → `200 OK` (`Graded`, có điểm)
- Ca 6: `GET http://localhost:5300/api/submissions/99999/notifications` → `404 Not Found`
- Ca 7: `GET http://localhost:5200/api/submissions/99999` → `404 Not Found`
- Ca 8: `POST http://localhost:5200/api/submissions` (JSON hỏng) → `400 Bad Request`

---

## 3. Ảnh minh chứng kết quả (B1 – B7)

> Tất cả ảnh được lưu tại `Bai7/anh/`, chụp toàn cửa sổ (`Win + Shift + S`), hiển thị rõ kết quả, đường dẫn thư mục có MSSV `dtc245200413` và mã commit ngắn (`git rev-parse --short HEAD`).

| Mã ảnh | Nội dung cần thể hiện | Ảnh minh chứng |
|---|---|---|
| **B1** | PowerShell chạy `docker run --hostname rmq-dtc245200413` và trình duyệt trang Overview hiện `rabbit@rmq-dtc245200413` | ![B1](anh/B1.png) |
| **B2** | PubSubDemo 4 cửa sổ: publisher phát 5 sự kiện, `order.*` nhận 3, `user.*` nhận 2, `#` nhận 5 (có `EVT-0413-...` và `[dtc245200413]`) | ![B2](anh/B2.png) |
| **B3** | RabbitMQ Management → Exchanges → `demo.events` có bảng Bindings 3 dòng (`order.*`, `user.*`, `#`), hiện `rabbit@rmq-dtc245200413` | ![B3](anh/B3.png) |
| **B4** | EduSubmit 7.3 chạy 4 cửa sổ end-to-end, máy khách nhận SignalR `score=8` cho bài `41301` | ![B4](anh/B4.png) |
| **B5** | Tab Connections hiện `Grading.Worker-dtc245200413`, `Notification.Api-dtc245200413` và `rabbit@rmq-dtc245200413` | ![B5](anh/B5.png) |
| **B6** | VS Code mở `requests.http` bên trái, phản hồi ca 5 (`200 OK`, `"status": "Graded"`) bên phải với mã bài `41301` | ![B6](anh/B6.png) |
| **B7** | **BT1:** Cửa sổ `Analytics.Worker` in đủ `submission.received` và `submission.graded`, thống kê `da nhan 1 bai, da cham 1 bai` | ![B7](anh/B7.png) |

---

## 4. Bảng phá thử (PT1 – PT4)

| Mã | Thao tác | Dự đoán (trước khi chạy) | Kết quả thực tế | Giải thích | Ảnh |
|---|---|---|---|---|---|
| **PT1** | Chạy đồng thời `EventSubscriber -- "order.*"` và `EventSubscriber -- "order.#"`, phát `order.created.v2` | Chỉ `order.#` nhận được; `order.*` không nhận được vì `order.created.v2` có 3 từ. | Cửa sổ `order.#` in dòng `Nhan: ... [order.created.v2]`; cửa sổ `order.*` không in gì. | Trong Topic Exchange của RabbitMQ, `*` khớp **đúng 1 từ** (nên `order.*` chỉ khớp `order.created`), còn `#` khớp **0 hoặc nhiều từ** nên `order.#` khớp cả `order.created.v2`. | ![PT1](anh/PT1.png) |
| **PT2** | Tắt `Notification.Api` (`Ctrl+C`), gửi ca 3 hai lần, mở tab Queues; sau đó bật lại `Notification.Api` | Worker không lỗi; 2 sự kiện nằm chờ trong hàng đợi bền `edusubmit.notifications.submission-graded`; bật lại sẽ nhận đủ cả 2. | Khi tắt: hàng đợi có `Ready = 2`, `Consumers = 0`. Khi bật lại: `Notification.Api` tự động nhận và xử lý đủ 2 sự kiện bị lỡ. | Hàng đợi của `Notification.Api` khai báo `durable: true`, `autoDelete: false` nên không bị xóa khi consumer tắt. Khác với P4-3 (chưa có hàng đợi/binding nên tin phát ra bị mất hẳn). | ![PT2a](anh/PT2a.png) ![PT2b](anh/PT2b.png) |
| **PT3** | Sửa tạm routing key ở `Grading.Worker` thành `"submission.grade"` (thiếu chữ `d`), chạy lại worker và máy khách | Worker không báo lỗi; máy khách chờ hết 15 giây rồi timeout. | Worker vẫn in `Da phat event submission.graded` bình thường; máy khách sau 15 giây in `Qua thoi gian cho thong bao SubmissionGraded.` | Exchange không báo lỗi khi không có hàng đợi khớp routing key (vì `mandatory: false`). Do `"submission.grade"` không khớp binding `"submission.graded"` nên sự kiện bị bỏ rơi. | ![PT3](anh/PT3.png) |
| **PT4** | Chạy `EventSubscriber -- "order.*"`, phát `dup` khi bật chống trùng (`processedIds.TryAdd`) và khi comment tắt khối chống trùng | Bật chống trùng: lần 2 bị bỏ qua. Tắt chống trùng: in và xử lý cả 2 lần. | **PT4a (bật):** lần 1 `Nhan: EVT-0413-83edd5`, lần 2 `Bo qua trung lap: EVT-0413-83edd5`. **PT4b (tắt):** cả 2 lần đều in `Nhan: EVT-0413-36e308`. | RabbitMQ giao tin theo cơ chế **at-least-once** nên tin có thể bị giao lặp. Kiểm tra `EventId` bằng `ConcurrentDictionary` đảm bảo **idempotency** (vẫn ack để RabbitMQ xóa tin). Nếu xử lý lặp sự kiện "đã thanh toán" trong thực tế sẽ gây trừ tiền kép / xuất kho 2 lần. | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |

---

## 5. Bài tập cộng điểm – BT1 (`Analytics.Worker`)

- **Mục tiêu:** Thêm dịch vụ thứ 3 (`Analytics.Worker`) đếm số bài đã nhận và số bài đã chấm mà **không sửa** `Grading.Worker` và `Notification.Api`.
- **Những thay đổi đã thực hiện:**
  1. `EduSubmit.Contracts/Messages.cs`: thêm hằng `SubmissionReceivedRoutingKey = "submission.received"`, hằng `AnalyticsQueue = "edusubmit.analytics.submission-events"` và record `SubmissionReceivedEvent`.
  2. `Submission.Api/Program.cs`: sau khi đẩy job vào `GradingQueue`, khai báo exchange `edusubmit.submission.events` và phát thêm sự kiện `submission.received`.
  3. Tạo mới project `Analytics.Worker` trong `EventDrivenNotificationSystem/src/Analytics.Worker`: khai báo hàng đợi bền riêng `AnalyticsQueue`, bind `submission.received` và `submission.graded`, đếm bằng `Interlocked.Increment` và in thống kê.
- **Kết quả:** Khi nộp bài `41301`, `Analytics.Worker` nhận `submission.received` (`da nhan 1 bai, da cham 0 bai`), và sau khi `Grading.Worker` chấm xong thì nhận tiếp `submission.graded` (`da nhan 1 bai, da cham 1 bai`). Xem ảnh **B7**.