# Bài 7 – Event-driven và Pub/Sub với RabbitMQ

- **Họ tên:** Lý Huy Hiệu
- **MSSV:** `dtc245200767`
- **4 số cuối MSSV:** `0767` (`SubmissionIdBase = 76700`, bài nộp đầu tiên = `76701`)
- **Container RabbitMQ:** `edusubmit-rabbitmq` (hostname `rmq-dtc245200767`, node `rabbit@rmq-dtc245200767`, version `3.13.7`)
- **Cổng kết nối:** AMQP `localhost:5673` → container `5672` | Management UI `http://localhost:15673` (`guest` / `guest`)
  > *Ghi chú:* Trên máy hiện có container `afp_rabbitmq` của một stack khác đang chiếm cổng `5672` và `15672`, nên `edusubmit-rabbitmq` được ánh xạ sang cặp cổng `5673 / 15673` để không ảnh hưởng container sẵn có. Có thể đổi lại cổng qua biến môi trường `RabbitMQ__Port` hoặc cấu hình `RabbitMq:Port` trong `appsettings.json`.

---

## 1. Cấu trúc thư mục

```text
Bai7/
├── PubSubDemo/
│   ├── PubSubDemo.sln
│   ├── .gitignore
│   └── src/
│       ├── EventContracts/
│       ├── EventPublisher/
│       └── EventSubscriber/
├── EventDrivenNotificationSystem/
│   ├── EventDrivenNotificationSystem.sln
│   ├── requests.http
│   ├── .gitignore
│   └── src/
│       ├── EduSubmit.Contracts/
│       ├── Submission.Api/
│       ├── Grading.Worker/
│       ├── Notification.Api/
│       ├── Submission.RealtimeClient/
│       └── Analytics.Worker/
├── anh/
└── README.md
```

---

## 2. Kết quả Bước 0 – Môi trường & RabbitMQ

- `.NET SDK`: `10.0.403`
- `Docker Engine`: Client `29.10.2`, Server `29.10.2` (`Docker Desktop 4.103.0`, context `desktop-linux`)
- Lệnh chạy container:
  ```powershell
  docker rm -f edusubmit-rabbitmq
  docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200767 --rm -d -p 5673:5672 -p 15673:15672 rabbitmq:3-management
  ```
- Log khởi động: `node : rabbit@rmq-dtc245200767`, `Server startup complete; 5 plugins started.`
- Kiểm tra cổng TCP `5673` và `15673`: `TcpTestSucceeded = True`.

---

## 3. Kết quả kiểm thử Phần 2 – `PubSubDemo`

- Build `PubSubDemo.sln`: **0 Warning(s), 0 Error(s)**.
- Bindings trên topic exchange `demo.events`:
  - `demo.subscriber.hash` ← `#`
  - `demo.subscriber.order.star` ← `order.*`
  - `demo.subscriber.user.star` ← `user.*`
- Chế độ mặc định (`all`): phát 5 sự kiện (`order.created`, `order.paid`, `order.shipped`, `user.registered`, `user.updated`):
  - `order.*` nhận **3** sự kiện (`EVT-0767-2E7EE0`, `EVT-0767-32AF0C`, `EVT-0767-319F2F`)
  - `user.*` nhận **2** sự kiện (`EVT-0767-8FF316`, `EVT-0767-C5447A`)
  - `#` nhận **5** sự kiện với cùng `EventId` ở bản sao.
- Chế độ `dup`: phát 2 lần `EVT-0767-247E27 [order.paid]` → subscriber xử lý lần 1, lần 2 in `Bo qua trung lap: EVT-0767-247E27` và vẫn `BasicAckAsync`.
- Chế độ `v2`: phát `EVT-0767-EE80FE [order.created]` version `"2.0"` có thêm trường `Priority = "High"` → subscriber cũ deserialize bình thường (`v2.0`), không lỗi (tương thích ngược).
- Mở thêm subscriber `"order.*"` thứ hai → bị broker chặn với lỗi `code=405 RESOURCE_LOCKED - cannot obtain exclusive access to locked queue 'demo.subscriber.order.star'`.

---

## 4. Kết quả kiểm thử Phần 3 – EduSubmit 7.3

- Build `EventDrivenNotificationSystem.sln`: **0 Warning(s), 0 Error(s)**.
- Tab Connections trên RabbitMQ hiển thị đủ:
  - `Submission.Api-dtc245200767` (`running`)
  - `Grading.Worker-dtc245200767` (`running`)
  - `Notification.Api-dtc245200767` (`running`)
- `Submission.RealtimeClient` (E2E): nộp bài `#76701` (`202 Accepted`), nhận thông báo SignalR `Score: 10/10`, `Status: Graded` sau **2.78 giây**.
- Kiểm thử `requests.http` (9 ca):
  | Ca | Request | Kết quả thực tế | Đánh giá |
  |----|---------|-----------------|----------|
  | 1 | `GET http://localhost:5200/` | `200 OK` – `[dtc245200767] Submission.Api is running (EduSubmit 7.3)` | ĐẠT |
  | 2 | `GET http://localhost:5300/` | `200 OK` – `{"service":"Notification.Api","student":"dtc245200767","status":"running"}` | ĐẠT |
  | 3 | `POST /api/submissions` (≥ 80 ký tự) | `202 Accepted` – `submissionId: 76702`, `status: "Processing"` | ĐẠT |
  | 4 | `GET /api/submissions/76702` | `200 OK` – `status: "Processing"` | ĐẠT |
  | 5 | `GET /api/submissions/76702/notifications` | `200 OK` – `score: 10`, `status: "Graded"` | ĐẠT |
  | 6 | `POST /api/submissions` (`answerText: ""`) | `400 Bad Request` | ĐẠT |
  | 7 | `GET /api/submissions/999999` | `404 Not Found` | ĐẠT |
  | 8 | `GET /api/submissions/999999/notifications` | `404 Not Found` | ĐẠT |
  | 9 | `POST /hubs/submissions/negotiate?negotiateVersion=1` | `200 OK` (có `connectionId`, `availableTransports`) | ĐẠT |

---

## 5. Kết quả Phần 4 – Phá thử PT1–PT4

| Ca | Dự đoán | Kết quả thật | Giải thích |
|----|---------|--------------|------------|
| **PT1** (`order.*` vs `order.#`, phát `order.created.v2`) | Chỉ `order.#` nhận được; `order.*` không nhận. | Đã phát `EVT-0767-54F273 [order.created.v2]`. `order.*` nhận **0** tin; `order.#` nhận đủ **1** tin (`v1.0`). | Trong RabbitMQ topic exchange, ký tự đại diện `*` khớp đúng **1 từ** (segment) phân tách bởi dấu `.`, nên `order.*` chỉ khớp `order.xxx` (2 từ) và không khớp `order.created.v2` (3 từ). Ngược lại, `#` khớp **0 hoặc nhiều từ** nên `order.#` khớp cả 2 từ lẫn 3 từ. |
| **PT2** (Tắt `Notification.Api`, nộp 2 bài rồi bật lại) | Tin nhắn nằm chờ trong queue bền (`Ready=2`, `Consumers=0`), không mất; bật lại sẽ tiêu thụ hết. | Sau khi nộp `#76701`, `#76702` lúc `Notification.Api` tắt, `rabbitmqctl list_queues` và Management API đều ghi nhận `edusubmit.notifications.submission-graded`: `messages_ready=2`, `consumers=0`. Khi bật lại `Notification.Api`, queue về `messages_ready=0`, `consumers=1` và truy xuất được cả 2 kết quả `score=10`. | Vì `edusubmit.notifications.submission-graded` được khai báo bền vững (`durable: true, exclusive: false, autoDelete: false`) và message được publish với `Persistent = true`, broker giữ nguyên message trên queue khi consumer tạm ngừng. Khi consumer kết nối lại, broker giao bù đầy đủ (decoupling theo thời gian). |
| **PT3** (Đổi tạm routing key ở `Grading.Worker` thành `"submission.grade"`) | `Notification.Api` không nhận được sự kiện → `Submission.RealtimeClient` timeout 15 giây. | `Grading.Worker` vẫn chấm xong `#76701` và ACK job, nhưng `Submission.RealtimeClient` in `TIMEOUT: Qua 15 giay van chua nhan duoc thong bao SignalR cho #76701.` (`ExitCode = 1`, `15.73s`). Đã khôi phục lại `MessagingNames.SubmissionGradedRoutingKey` và build lại. | Binding của queue `edusubmit.notifications.submission-graded` yêu cầu khớp chính xác `"submission.graded"`. Khi publisher gõ sai thành `"submission.grade"` và `mandatory: false`, exchange không tìm thấy queue phù hợp nên lặng lẽ loại bỏ message (silent drop) mà không báo lỗi cho publisher. |
| **PT4** (Bật vs tắt idempotency với `-- dup`) | Có idempotency chỉ xử lý 1 lần; tắt đi sẽ xử lý cả 2 bản trùng. | **PT4a (có idempotency):** nhận `EVT-0767-C166EE` lần 1, lần 2 in `Bo qua trung lap: EVT-0767-C166EE`. **PT4b (comment out khối `TryAdd`):** xử lý `EVT-0767-F07997` **2 lần liên tiếp** (`10:53:57` và `10:53:58`). Đã bỏ comment khôi phục và build lại. | RabbitMQ đảm bảo mô hình giao tin **at-least-once** nên message trùng có thể xuất hiện khi mạng chập chờn hoặc retry. Consumer bắt buộc phải xử lý **idempotent** (nhớ `EventId` đã xử lý bằng `ConcurrentDictionary` hoặc lưu DB) để tránh thực thi trùng nghiệp vụ. |

---

## 6. Kết quả Phần 5 – Mở rộng BT1 & BT3

### BT1 – `Analytics.Worker`
- Bổ sung vào `EduSubmit.Contracts/Messages.cs`: `SubmissionReceivedRoutingKey = "submission.received"`, `AnalyticsQueue = "edusubmit.analytics.submission-events"`, record `SubmissionReceivedEvent`.
- Cập nhật `Submission.Api/Program.cs` khai báo `edusubmit.submission.events` và phát sự kiện `submission.received` sau khi đẩy job chấm điểm.
- Tạo mới `Analytics.Worker` (không sửa `Grading.Worker` và `Notification.Api` cho BT1) với queue bền `edusubmit.analytics.submission-events`, bind cả `submission.received` và `submission.graded`.
- Kết quả kiểm thử thực tế khi nộp 2 bài `#76701` (10 điểm) và `#76702` (8 điểm):
  - `[submission.received] #76701 -> da nhan 1 bai, da cham 0 bai`
  - `[submission.received] #76702 -> da nhan 2 bai, da cham 0 bai`
  - `[submission.graded] #76701 (10/10) -> da nhan 2 bai, da cham 1 bai`
  - `[submission.graded] #76702 (8/10) -> da nhan 2 bai, da cham 2 bai`

### BT3 – Ghi log `notifications.jsonl` trong `Notification.Api`
- `Notification.Api` ghi nối mỗi thông báo nhận được thành 1 dòng JSON vào `src/Notification.Api/notifications.jsonl` bằng `File.AppendAllTextAsync` (đồng bộ bằng `SemaphoreSlim`).
- Nội dung mẫu sau kiểm thử:
  ```json
  {"SubmissionId":76701,"StudentId":"dtc245200767","AssignmentCode":"BAI7-BT1","Score":10,"Feedback":"Bai lam day du, chi tiet (102 ky tu).","Status":"Graded","GradedAt":"2026-12-23T03:55:02.6877901+00:00"}
  {"SubmissionId":76702,"StudentId":"dtc245200767","AssignmentCode":"BAI7-BT3","Score":8,"Feedback":"Bai lam kha tot (48 ky tu).","Status":"Graded","GradedAt":"2026-12-23T03:55:04.7286899+00:00"}
  ```
- **Vì sao khi ghi tệp lỗi phải gọi `BasicNackAsync(..., requeue: false)` thay vì `requeue: true`?**
  Nếu lỗi ghi tệp là lỗi **bền vững** (ví dụ: đường dẫn không tồn tại, hết dung lượng ổ đĩa, thiếu quyền ghi, file bị khóa cứng), việc đặt `requeue: true` sẽ đẩy message quay lại đầu queue và broker giao lại **ngay lập tức thành vòng lặp vô hạn (poison message loop)**, làm nghẽn consumer, tốn 100% CPU/log và chặn các message hợp lệ phía sau. Dùng `requeue: false` giúp loại bỏ message khỏi vòng lặp (hoặc định tuyến sang Dead-Letter Exchange / DLQ nếu có cấu hình) để kỹ sư kiểm tra và xử lý sự cố đĩa/quyền sau.

---

## 7. Danh sách ảnh cần chụp thủ công lưu vào `Bai7/anh/`

1. **`B1.png`** – PowerShell chạy `dotnet --version`, `docker ps` + trang Overview RabbitMQ (`http://localhost:15673`) thấy node `rabbit@rmq-dtc245200767`.
2. **`B2.png`** – 4 cửa sổ terminal `PubSubDemo` (`order.*`, `user.*`, `#`, và publisher mặc định nhận 3 / 2 / 5).
3. **`B3.png`** – Tab Exchanges → `demo.events` → mục **Bindings** trên RabbitMQ UI (`order.*`, `user.*`, `#`).
4. **`B4.png`** – 4 cửa sổ terminal EduSubmit 7.3 (`Submission.Api`, `Notification.Api`, `Grading.Worker`, `Submission.RealtimeClient`).
5. **`B5.png`** – Tab **Connections** trên RabbitMQ UI có `Submission.Api-dtc245200767`, `Notification.Api-dtc245200767`, `Grading.Worker-dtc245200767`.
6. **`B6.png`** – VS Code chạy `requests.http` ca 5 (`GET /api/submissions/76701/notifications` trả `200 OK`).
7. **`B7.png`** – Cửa sổ `Analytics.Worker` (BT1) in thống kê `da nhan X bai, da cham Y bai` cùng tab Bindings của `edusubmit.submission.events`.
8. **`PT1.png`** – Hai terminal `order.*` và `order.#` khi phát `order.created.v2`.
9. **`PT2a.png`** – Tab Queues trên RabbitMQ UI khi tắt `Notification.Api` và gửi 2 bài (`Ready = 2`, `Consumers = 0`).
10. **`PT2b.png`** – Sau khi bật lại `Notification.Api` (`Ready = 0`, `Consumers = 1`, log nhận lại 2 bài).
11. **`PT3.png`** – Terminal `Submission.RealtimeClient` timeout 15 giây khi `Grading.Worker` phát sai routing key `"submission.grade"`.
12. **`PT4a.png`** – Terminal `order.*` phát `-- dup` khi **có** idempotency (`Bo qua trung lap`).
13. **`PT4b.png`** – Terminal `order.*` phát `-- dup` khi **comment** khối idempotency (xử lý 2 lần).
