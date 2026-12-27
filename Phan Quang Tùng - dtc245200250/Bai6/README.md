# Bài 6: Xử lý bất đồng bộ với hàng đợi và Worker Service (RabbitMQ)

- **Họ và tên:** Phan Quang Tùng
- **MSSV:** `DTC245200250`
- **Lớp:** CNTT K23E
- **Học phần:** Phát triển ứng dụng phân tán

---

## Giải thích

### Câu 1: Vì sao `POST /api/submissions` trả `202 Accepted` chứ không phải `200 OK` (hay `201 Created`)?

- **`200 OK`** mang ngữ nghĩa yêu cầu đã được **xử lý hoàn tất ngay trong chu kỳ HTTP** và phản hồi đã chứa kết quả cuối cùng (ví dụ đã chấm xong và có điểm số ngay). Trong thực tế của EduSubmit, mỗi bài chấm mất khoảng 2 giây; nếu `Submission.Api` đợi chấm xong mới trả `200 OK`, khi có hàng trăm sinh viên nộp bài sát giờ khóa sổ, luồng HTTP sẽ bị giữ treo và gây timeout hàng loạt.
- **`201 Created`** dùng khi tài nguyên đích đã được tạo hoàn chỉnh và sẵn sàng sử dụng ngay.
- **`202 Accepted`** (theo chuẩn HTTP RFC 9110) phản ánh đúng bản chất xử lý bất đồng bộ: *"API đã kiểm tra hợp lệ, tiếp nhận yêu cầu và đưa công việc vào hàng đợi RabbitMQ (`edusubmit.grading.jobs`), nhưng quá trình chấm bài nền chưa hoàn tất"*. Kèm mã `202 Accepted` (~105 ms so với ~2090 ms khi chấm đồng bộ), API trả về `status: "Processing"` cùng header `Location: /api/submissions/{id}` để client tra cứu trạng thái về sau.

### Câu 2: Ý nghĩa của `Ready` và `Unacked` trên RabbitMQ (`http://localhost:15672` tab Queues) và luồng 5 bước

1. **Ý nghĩa `Ready` và `Unacked`:**
   - **`Ready` (`messages_ready`):** Số lượng thông điệp đang nằm chờ trong hàng đợi trên RabbitMQ Broker, **chưa được giao cho bất kỳ worker nào** (hoặc vừa được Broker thu hồi về khi worker cũ mất kết nối / gọi `BasicNack(requeue: true)`). Khi `Ready` tăng cao liên tục nghĩa là tốc độ nộp bài đang vượt tốc độ chấm của dàn worker.
   - **`Unacked` (`messages_unacknowledged`):** Số lượng thông điệp mà RabbitMQ **đã đẩy xuống cho worker đang xử lý dở** nhưng Broker **chưa nhận lại tín hiệu xác nhận `BasicAck`** (do cấu hình `autoAck: false`). RabbitMQ vẫn giữ bản sao các thông điệp ở trạng thái `Unacked`: chỉ khi worker chấm xong và gửi `BasicAck` thì tin mới bị xóa; nếu worker sập trước khi `BasicAck`, toàn bộ tin ở `Unacked` sẽ tự động chuyển ngược về `Ready` để giao cho worker khác, đảm bảo **không mất bài nộp**.

2. **Luồng xử lý 5 bước (tách đoạn đồng bộ và đoạn bất đồng bộ):**

```mermaid
sequenceDiagram
    participant C as Client (Sinh viên)
    participant API as Submission.Api (:5000)
    participant MQ as RabbitMQ (edusubmit.grading.jobs)
    participant W as Grading.Worker (W1..Wn)

    Note over C,MQ: ĐOẠN ĐỒNG BỘ (~105 ms)
    C->>API: 1. POST /api/submissions (JSON bài nộp)
    API->>MQ: 3. BasicPublish GradingJobMessage (Persistent=true)
    API-->>C: 2. 202 Accepted + Location: /api/submissions/{id}

    Note over MQ,W: ĐOẠN BẤT ĐỒNG BỘ (Tách rời thời gian)
    MQ->>W: 4. Giao thông điệp (BasicQos prefetchCount = 1)
    W->>W: 5. Chấm bài nền (~2 giây)
    W->>MQ: 5. BasicAck (Xác nhận xong -> xóa khỏi hàng đợi)
```

### Câu 3: Khi nhiều worker cùng đọc một hàng đợi (`Competing Consumers`) và khi thêm `Notification.Worker` cùng nghe `edusubmit.grading.jobs`

1. **Khi nhiều `Grading.Worker` (`W1`, `W2`, `W3`) cùng nghe `edusubmit.grading.jobs`:**
   - Đây là mô hình **Competing Consumers (người tiêu thụ cạnh tranh)**. Mỗi thông điệp trong một hàng đợi chỉ được RabbitMQ giao cho **duy nhất một worker** (không trùng lặp, không bỏ sót).
   - Khi kết hợp `BasicQos(prefetchCount: 1)` (**Fair Dispatch**), mỗi worker chỉ giữ tối đa 1 tin `Unacked` tại một thời điểm; worker nào chấm xong và gọi `BasicAck` trước sẽ lập tức nhận bài kế tiếp. Trong thực nghiệm với 10 bài nộp (`1001..1010`), 3 worker tự động chia tải `W1: 3 bài`, `W2: 4 bài`, `W3: 3 bài`, rút ngắn tổng thời gian từ `20 giây` xuống còn `8 giây`.
2. **Khi thêm `Notification.Worker` cùng nghe chung hàng đợi `edusubmit.grading.jobs`:**
   - **Hiện tượng xảy ra:** `Notification.Worker` sẽ **tranh và cướp thông điệp** của `Grading.Worker`. Do `Notification.Worker` chỉ ghi nhật ký tức thời rồi gọi `BasicAck` ngay (không chờ 2 giây chấm điểm), trong thực nghiệm gửi 4 bài (`1012..1015`), `Notification.Worker` đã cướp mất 3/4 bài (`1012`, `1014`, `1015`) và xóa chúng khỏi hàng đợi; các bài này **vĩnh viễn không bao giờ được chấm điểm**.
   - **Nguyên nhân:** Một hàng đợi đơn lẻ trong RabbitMQ dùng để **chia việc** giữa các worker cùng vai trò, không phải để phát bản sao cho nhiều dịch vụ khác chức năng.
   - **Cách khắc phục đúng chuẩn (`Fanout Exchange`):** `Submission.Api` publish sự kiện vào một **`Fanout Exchange`** (ví dụ `edusubmit.submissions.fanout`). Tạo **2 hàng đợi độc lập** cùng bind vào exchange đó: `edusubmit.grading.jobs` (chỉ dành cho dàn `Grading.Worker`) và `edusubmit.notifications.jobs` (chỉ dành cho `Notification.Worker`). Khi có 1 bài nộp mới, `Fanout Exchange` nhân bản thông điệp sang cả hai hàng đợi để hai dịch vụ xử lý song song mà không tranh tin của nhau.

---

## Minh chứng chạy đúng

- **CD1 — Chạy đúng `Submission.Api` (:5000), `Grading.Worker` và RabbitMQ Management `http://localhost:15672` (Tab Queues):**

![CD1](anh/CD1.png)

- **CD2 — Chạy đúng `TaskQueueDemo` (`MessageSender` + `TaskProcessor` W1/W2 xử lý `Ack`/`Nack`) & BT2 3 Worker trên `http://localhost:15672`:**

![CD2](anh/CD2.png)

---

## Bảng phá thử

| Ca | Thao tác | Dự đoán | Kết quả thật | Giải thích | Ảnh |
| --- | --- | --- | --- | --- | --- |
| PT1 | Gửi `POST /api/submissions` thiếu `answerText` (bỏ qua validate bằng `X-Skip-Validation: true` để tái hiện lỗi gốc; đồng thời đối chiếu chế độ mặc định có validate) | API không validate vẫn trả `202 Accepted`, nhưng `Grading.Worker` bị lỗi `NullReferenceException` trước `BasicAck`, để lại `Unacked = 1`. Khi bật validate mặc định, API chặn `400 Bad Request`. | API vẫn trả `202 Accepted` (`submissionId: 1005`), `Grading.Worker` văng `NullReferenceException` tại `job.AnswerText.Trim().Length` trước khi kịp gọi `BasicAckAsync`, hàng đợi `edusubmit.grading.jobs` trên RabbitMQ `15672` kẹt `Ready = 0, Unacked = 1, Total = 1`. *(Khi bật validate mặc định: API trả ngay `400 Bad Request`.)* | Dữ liệu thiếu trường lọt qua cổng API trở thành thông điệp độc hại (poison message) làm worker văng ngoại lệ trước dòng `BasicAck`, khiến tin kẹt mãi ở `Unacked = 1` và tắc luôn worker do `prefetchCount = 1`. Cần validate chặt ở API (`400`) kết hợp `try/catch` + `BasicNack(requeue: false)` ở worker. | ![PT1](anh/PT1.png) |
| PT2 | Tắt container RabbitMQ (`docker stop edusubmit-rabbitmq`) rồi gửi `POST /api/submissions` | `Submission.Api` không thể kết nối TCP `5672` tới broker nên trả `500 Internal Server Error` kèm `BrokerUnreachableException`. | Nhận `HTTP 500 InternalServerError` kèm ngoại lệ `RabbitMQ.Client.Exceptions.BrokerUnreachableException: None of the specified endpoints were reachable`, trình duyệt truy cập `http://localhost:15672` báo `ERR_CONNECTION_REFUSED`. | Khi RabbitMQ dừng và API không có lớp lưu tạm cục bộ (Outbox), API bắt buộc báo lỗi `500` chứ không được trả `202 Accepted` giả tạo vì sẽ làm mất bài nộp. | ![PT2](anh/PT2.png) |
| PT3 | Đặt `GRADING_DELAY_SECONDS=10` trên `W1`, gửi 1 bài nộp `#1004`, tắt đột ngột `W1` ở giây thứ 2 giữa lúc đang chấm (`PT3a`), sau đó bật worker khác `W2` (`PT3b`) | Khi `W1` đang chấm thì `Unacked = 1`; tắt `W1` trước `BasicAck` thì `Unacked 1` chuyển về `Ready 1`; bật `W2` thì `W2` nhận lại tin kèm `[GIAO LAI]` và chấm xong về `Ready 0, Unacked 0`. | `PT3a`: `W1` nhận `#1004` (`Ready = 0, Unacked = 1`) → tắt đột ngột `W1` → RabbitMQ `15672` chuyển ngay về `Ready = 1, Unacked = 0`. `PT3b`: Bật `W2` → in `Nhan submission 1004 ... [GIAO LAI]` → `Da cham submission 1004: score=8` → `Ready = 0, Unacked = 0`. | Cơ chế `autoAck: false` đảm bảo không mất việc (At-least-once): khi kết nối TCP của `W1` đứt trước khi gửi `BasicAck`, RabbitMQ tự thu hồi tin từ `Unacked` về `Ready` và gắn cờ `Redelivered = true` khi giao cho `W2`. | ![PT3a](anh/PT3a.png) ![PT3b](anh/PT3b.png) |
| PT4 | Tắt toàn bộ `Grading.Worker`, gửi 3 bài nộp `1001..1003` qua `POST /api/submissions` (`PT4a`), sau đó bật lại `Grading.Worker (W1)` (`PT4b`) | Cả 3 yêu cầu vẫn nhận `202 Accepted`, hàng đợi tích lũy `Ready = 3, Unacked = 0`. Khi bật lại `W1`, 3 bài được chấm lần lượt và `Ready` giảm từ `3` về `0`. | `PT4a`: 3 lần `POST` đều trả `202 Accepted` (~105 ms), `edusubmit.grading.jobs` có `Ready = 3, Unacked = 0, Consumers = 0`. `PT4b`: Bật lại `W1` → lần lượt in `Da cham submission 1001`, `1002`, `1003` → `Ready = 0, Unacked = 0`. | Minh chứng tính tách rời thời gian (temporal decoupling) và lưu trữ bền vững (`durable: true`, `Persistent: true`): API vẫn nhận bài bình thường khi worker tạm dừng, và bài tồn đọng được xử lý sạch khi worker bật lại. | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |

---

## Bài tập mở rộng (BT1 – BT4)

### BT1 — Mức ưu tiên `Priority` (`1..3`)
- Bổ sung `int Priority = 1` vào `SubmitAssignmentRequest` và `GradingJobMessage` trong `EduSubmit.Contracts/Messages.cs`.
- `Submission.Api` kiểm tra `priority` ngoài khoảng `1..3` trả `400 Bad Request` (`"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."`).
- `Grading.Worker` in rõ `priority` trên dòng kết quả chấm (`Da cham submission 1004: score=8, student=dtc245200250, priority=3`).

### BT2 — Thực nghiệm 3 `Grading.Worker` (`W1`, `W2`, `W3`) chia tải 10 bài nộp (`1001..1010`)

| Worker | Danh sách `SubmissionId` đã chấm | Số bài | Thời gian | Trùng / Sót |
| --- | --- | :---: | --- | --- |
| `W1` | `1002`, `1005`, `1009` | 3 | `08:54:33` → `08:54:39` (6s) | Không |
| `W2` | `1001`, `1004`, `1007`, `1010 (priority=3)` | 4 | `08:54:33` → `08:54:41` (8s) | Không |
| `W3` | `1003`, `1006`, `1008` | 3 | `08:54:33` → `08:54:39` (6s) | Không |
| **Tổng** | **Đủ 10 bài (`1001` → `1010`)** | **10** | **8 giây** *(1 worker mất 20 giây)* | **0 trùng, 0 sót** |

![BT2](anh/e3-bt2-ba-worker-10-bai.png)

### BT3 & BT4
- **BT3** (Tắt worker giữa chừng và giao lại): Đã trình bày chi tiết ở ca **PT3** (`PT3a.png`, `PT3b.png`).
- **BT4** (`Notification.Worker` nghe chung hàng đợi): Đã phân tích đầy đủ ở **Câu 3** kèm minh chứng:

![BT4](anh/e5-bt4-notification-va-phathu.png)

---

## Cấu trúc thư mục & Hướng dẫn chạy

```text
Bai6/
├── README.md
├── anh/
│   ├── CD1.png, CD2.png
│   ├── PT1.png, PT2.png, PT3a.png, PT3b.png, PT4a.png, PT4b.png
│   └── (các ảnh bổ sung b1, b2, e3, e5)
├── TaskQueueDemo/                    # MessageSender + TaskProcessor + Messaging.Contracts
└── AsyncQueueSubmissionSystem/       # Submission.Api (:5000) + Grading.Worker + EduSubmit.Contracts + requests.http (10 ca)
```

```powershell
# 1. Khởi chạy RabbitMQ (AMQP 5672, Management UI http://localhost:15672 - guest/guest)
docker run -d --name edusubmit-rabbitmq -p 5672:5672 -p 15672:15672 rabbitmq:3-management

# 2. Chạy Phần 1 (TaskQueueDemo)
cd TaskQueueDemo
dotnet run --project src/MessageSender -- 5
dotnet run --project src/TaskProcessor -- --Worker:Name=W1

# 3. Chạy Phần 2 (AsyncQueueSubmissionSystem)
cd ../AsyncQueueSubmissionSystem
dotnet run --project src/Submission.Api
dotnet run --project src/Grading.Worker -- W1
```
