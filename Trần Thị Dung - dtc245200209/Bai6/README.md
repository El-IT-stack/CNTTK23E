# Bài 6: Xử lý bất đồng bộ với Hàng đợi (RabbitMQ) và Worker Service

- **Sinh viên:** Trần Thị Dung
- **MSSV:** `dtc245200209`
- **Môn học:** Phát triển ứng dụng phân tán (`CNTTK23E`)

---

## 1. Cấu trúc thư mục & Lệnh chạy

```text
Bai6/
├── .gitignore
├── README.md
├── requests.http                     # 9 ca kiểm thử REST Client (gồm BT1, phá thử, ghi chú tắt RabbitMQ)
├── AnhKetQua/                        # Ảnh kết quả chạy 01 -> 08
├── TaskQueueDemo/                    # Phần 2: Demo RabbitMQ + Worker Service (BackgroundService)
│   ├── TaskQueueDemo.slnx
│   └── src/
│       ├── Messaging.Contracts/      # QueueNames ("demo.task.queue") & TaskMessage
│       ├── MessageSender/            # Producer (hỗ trợ số lượng, tên việc, priority 1..3, "hong")
│       └── TaskProcessor/            # Worker Service (prefetch, autoAck:false, ack/nack 3 nhánh)
└── AsyncQueueSubmissionSystem/       # Phần 3: EduSubmit chấm bài nền + BT1
    ├── AsyncQueueSubmissionSystem.slnx
    ├── requests.http
    └── src/
        ├── EduSubmit.Contracts/      # MessagingNames ("edusubmit.grading.jobs") & 4 record (có Priority)
        ├── Submission.Api/           # Web API cổng 5000: GET /, POST /api/submissions (202/400), GET status
        └── Grading.Worker/           # Console Consumer chấm 2s, in priority, hỗ trợ WORKER_NAME & prefetch
```

### Lệnh chạy nhanh (3 cửa sổ Terminal)

1. **Cửa sổ 1 – Bật RabbitMQ (Docker):**
   ```powershell
   docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
   ```
   Trang quản trị: `http://localhost:15672` (`guest` / `guest`).

2. **Chạy Phần 2 – `TaskQueueDemo`:**
   ```powershell
   dotnet build TaskQueueDemo/TaskQueueDemo.slnx
   dotnet run --project TaskQueueDemo/src/MessageSender -- 5
   dotnet run --project TaskQueueDemo/src/MessageSender -- 2 "gap" 3
   dotnet run --project TaskQueueDemo/src/TaskProcessor
   dotnet run --project TaskQueueDemo/src/TaskProcessor -- --Worker:Name=W2
   ```

3. **Chạy Phần 3 – `AsyncQueueSubmissionSystem` (EduSubmit):**
   ```powershell
   # Cửa sổ 2 - API (cổng 5000)
   dotnet build AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx
   dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api

   # Cửa sổ 3 - Grading.Worker
   $env:WORKER_NAME="W1"; dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
   ```

---

## 2. Giải thích kiến trúc & Cơ chế hoạt động

### 2.1. Vì sao trả `202 Accepted` thay vì `200 OK`? (Độ trễ phản hồi vs. Thời gian xử lý thực tế)
- **Ở mô hình đồng bộ (Bài 5 – gRPC):** Khi sinh viên bấm nộp bài, `Submission.Api` phải gọi sang dịch vụ chấm, đứng chờ toàn bộ quá trình chấm (~2 giây) rồi mới trả `200 OK`. Tổng thời gian máy khách chờ là ~2.018 ms. Nếu hàng trăm sinh viên nộp cùng lúc sát hạn chót, kết nối HTTP và thread bị giữ chặt, dễ gây nghẽn hoặc timeout.
- **Ở mô hình bất đồng bộ (Bài 6 – RabbitMQ):** Khi nhận `POST /api/submissions`, `Submission.Api` **không chấm bài**. Nó chỉ làm 3 việc nhẹ:
  1. Kiểm tra đầu vào hợp lệ (`studentId`, `answerText`, `priority` trong `1..3`) và cấp mã `submissionId`, lưu trạng thái `"Processing"`.
  2. Đóng gói `GradingJobMessage` (JSON) gửi vào hàng đợi `edusubmit.grading.jobs`.
  3. Trả ngay `202 Accepted` kèm header `Location` và `statusUrl` (`/api/submissions/{id}`) chỉ sau **≈ 10 ms**.
- **Lưu ý quan trọng:** Hàng đợi **không làm thuật toán chấm một bài nhanh hơn** (mỗi bài vẫn mất 2 giây ở `Grading.Worker`). Nó chỉ **dời thời gian chờ ra khỏi kết nối HTTP** sang tiến trình nền. Muốn tăng thông lượng (chấm nhanh tổng 10 bài), ta tăng số lượng worker chạy song song (horizontal scaling).

### 2.2. Sơ đồ luồng 5 bước của EduSubmit (Bài 6)

```mermaid
flowchart LR
    C["Sinh viên (Client)"] -->|"① POST /api/submissions (Đồng bộ HTTP)"| API["Submission.Api :5000 (Producer)"]
    API -->|"② 202 Accepted + submissionId + statusUrl (~10ms)"| C
    API -->|"③ BasicPublishAsync (JSON, Persistent=true)"| Q["RabbitMQ :5672\nQueue: edusubmit.grading.jobs\n(durable: true)"]
    Q -->|"④ BasicConsumeAsync / Deliver (Bất đồng bộ)"| W["Grading.Worker (Consumer)"]
    W -->|"⑤ Chấm 2s -> in kết quả -> BasicAckAsync"| Q
```

- **Bước 1–2 (Đồng bộ – nhanh):** Máy khách gửi `POST /api/submissions` → API kiểm tra đầu vào, cấp `submissionId` (trạng thái `Processing`), trả ngay `202 Accepted` kèm `statusUrl`.
- **Bước 3 (Đưa vào hàng đợi):** API tuần tự hóa `GradingJobMessage` sang JSON UTF-8 byte và gọi `BasicPublishAsync` qua default exchange `""` với `routingKey = "edusubmit.grading.jobs"`, `Persistent = true`.
- **Bước 4 (Giao việc bất đồng bộ):** RabbitMQ chủ động đẩy thông điệp (`notify` qua `AsyncEventingBasicConsumer`) cho một `Grading.Worker` đang rảnh (mỗi worker giữ tối đa 1 việc nhờ `BasicQosAsync(prefetchCount: 1)`).
- **Bước 5 (Xử lý & xác nhận):** Worker chấm bài trong 2 giây, in kết quả kèm `priority`, xong mới gọi `BasicAckAsync` (`autoAck: false`) để broker xóa thông điệp khỏi hàng đợi.

### 2.3. Giải thích `Ready`, `Unacked` và Tách rời thời gian (`durable` / `persistent`)
- **`Ready`:** Số thông điệp đang nằm chờ trong hàng đợi, chưa được giao cho worker nào. Khi tắt `Grading.Worker` và nộp bài, API vẫn trả `202 Accepted`, số `Ready` tăng lên; bật lại worker thì toàn bộ bài tồn tự động được rút ra chấm tiếp mà không mất bài nào (đặc tính **tách rời thời gian – temporal decoupling**).
- **`Unacked`:** Số thông điệp đã được RabbitMQ giao cho worker đang xử lý nhưng worker chưa gửi `BasicAckAsync`. Nếu worker sập giữa chừng trước khi ACK, kết nối TCP đứt → RabbitMQ lập tức chuyển thông điệp từ `Unacked` quay về `Ready` và giao lại cho worker khác kèm cờ `Redelivered = true` (`GIAO LAI`) → đảm bảo ngữ nghĩa **at-least-once**.
- **Độ bền khi restart broker:** Kết hợp cả `durable: true` khi khai báo hàng đợi (`QueueDeclareAsync`) **và** `Persistent = true` trên `BasicProperties` khi gửi tin nhắn giúp hàng đợi và tin nhắn được ghi xuống đĩa, không bị mất khi RabbitMQ khởi động lại.

---

## 3. Bài tập cuối chương (BT1 – BT4)

### BT1 (Bắt buộc): Thêm `Priority` và kiểm tra đầu vào trả `400`
- Đã thêm `int Priority = 1` vào cuối `SubmitAssignmentRequest` và `GradingJobMessage` trong `EduSubmit.Contracts/Messages.cs` (giá trị mặc định `1` giúp tương thích ngược với client cũ).
- `Submission.Api` kiểm tra:
  - Thiếu `studentId` hoặc `answerText` → `400 Bad Request` (`{"error":"studentId va answerText la bat buoc."}`).
  - `priority < 1 || priority > 3` (ví dụ `priority = 9`) → `400 Bad Request` (`{"error":"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."}`).
  - `priority = 3` → `202 Accepted`, đẩy vào hàng đợi và `Grading.Worker` in `priority=3`.

### BT2: Chạy 3 `Grading.Worker` cùng lúc với 10 bài nộp (chạy thật)
Khởi chạy 3 tiến trình `Grading.Worker` với `WORKER_NAME=W1`, `W2`, `W3` (`BasicQosAsync(prefetchCount: 1)`, `delay = 2s`) và gửi liên tiếp 10 bài (`#1003` → `#1012`). Trong lúc đang chấm, `rabbitmqctl list_queues` hiển thị: `edusubmit.grading.jobs Ready=4 Unacked=3 Consumers=3`.

| Worker | Các bài đã chấm (SubmissionId) | Số bài | Tổng thời gian |
| :--- | :--- | :---: | :---: |
| **W1** | `1003`, `1006`, `1009`, `1012` | **4** | ~8 giây |
| **W2** | `1004`, `1007`, `1010` | **3** | ~6 giây |
| **W3** | `1005`, `1008`, `1011` | **3** | ~6 giây |
| **Tổng** | **10 bài (`1003`–`1012`), không trùng bài nào** | **10** | **~8 giây** (so với 20 giây nếu 1 worker) |

- **Giải thích:** 3 worker cùng lắng nghe một hàng đợi hoạt động theo mẫu **Competing Consumers** (các bên tiêu thụ cạnh tranh). Mỗi thông điệp chỉ được RabbitMQ giao cho **đúng một** worker; nhờ `prefetchCount = 1`, worker nào chấm xong mới nhận tiếp nên chia đều `4 / 3 / 3` và giảm tổng thời gian chấm 10 bài từ ~20s xuống ~8s mà không cần sửa `Submission.Api`.

### BT3: Tắt worker trước khi ACK, bật lại quan sát giao lại
- Đặt `autoAck: false`, chỉ gọi `BasicAckAsync` sau `Task.Delay`.
- Khi worker `W1` đang cầm bài (trang RabbitMQ hiện `Ready = 0, Unacked = 1`) mà bị tắt đột ngột (`Ctrl+C` / kill), RabbitMQ phát hiện kết nối đóng chưa ACK nên tự đưa bài về `Ready = 1, Unacked = 0`.
- Khi bật worker khác (`W2`), `W2` nhận lại đúng bài đó với cờ `ea.Redelivered == true` (in `GIAO LAI`), chấm xong và ACK → hàng đợi về `Ready = 0, Unacked = 0`.

### BT4: `Notification.Worker` nghe cùng hàng đợi `edusubmit.grading.jobs`
- **Kết quả khi nghe chung một hàng đợi:** `Grading.Worker` và `Notification.Worker` **KHÔNG cùng nhận được mọi bài nộp**. Vì RabbitMQ mặc định chia tải (Competing Consumers) trên cùng một queue, hai worker sẽ **tranh nhau lấy tin nhắn** (ví dụ gửi 4 bài thì `Notification.Worker` có thể lấy mất 2–3 bài). Những bài bị `Notification.Worker` lấy mất sẽ không bao giờ tới tay `Grading.Worker` để chấm và bị kẹt ở trạng thái `Processing` mãi mãi.
- **Đề xuất cách sửa (Fanout Exchange):** Dùng mô hình **Pub/Sub với `fanout` exchange** (tương tự Bài 7):
  - Thay vì dùng chung một queue cho hai nghiệp vụ khác nhau, tạo một `fanout` exchange (ví dụ `edusubmit.events` cho sự kiện `SubmissionGraded`).
  - Mỗi dịch vụ tạo và bind **một hàng đợi riêng** vào `fanout` exchange đó: `edusubmit.notification.queue` cho `Notification.Worker` và `edusubmit.audit.queue` cho dịch vụ ghi nhật ký.
  - Khi đó `fanout` exchange sao chép sự kiện sang **tất cả** các queue đã bind, giúp mọi dịch vụ đều nhận đủ thông điệp mà không tranh cướp việc của nhau.

---

## 4. Bảng Phá thử (Đủ 4 cột, có Dự đoán trước & ca bắt buộc `POST thiếu answerText`)

### 4.1. Phá thử `TaskQueueDemo`

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| :--- | :--- | :--- | :--- |
| Đặt `autoAck: true`, tắt worker khi đang xử lý | Thông điệp sẽ bị mất vì broker đã coi như xong ngay khi gửi | Thông điệp MẤT (`3 → 2`), không worker nào chấm lại | `autoAck: true` khiến broker xóa ngay thông điệp khi vừa giao |
| Quên gọi `BasicAckAsync` (với `autoAck: false`) | Tin nhắn bị kẹt ở trạng thái `Unacked`, tắt worker thì quay về hàng đợi | `Unacked` tăng mãi; khi tắt worker, toàn bộ tin nhắn quay về `Ready` | Broker chờ xác nhận từ worker; khi mất kết nối TCP sẽ trả lại queue |
| Bên nhận gõ sai tên hàng đợi | Không báo lỗi nhưng worker sẽ không nhận được việc nào | Không lỗi; worker chờ mãi; trang 15672 xuất hiện 2 hàng đợi khác tên | `QueueDeclareAsync` tự tạo hàng đợi mới nếu tên chưa tồn tại |
| Khai báo lại cùng tên queue với `durable: false` | RabbitMQ báo lỗi xung đột cấu hình hàng đợi | Lỗi `406 PRECONDITION_FAILED` | Hàng đợi cùng tên bắt buộc phải khớp mọi tham số (`durable`, `exclusive`, `autoDelete`) |
| `docker restart edusubmit-rabbitmq` | Tin nhắn có `Persistent = true` vẫn còn, tin nhắn không persistent sẽ mất | Hàng đợi (`durable: true`) và tin nhắn `Persistent = true` còn nguyên; không persistent bị mất | Chỉ thông điệp bền được ghi xuống đĩa cứng |
| Tắt RabbitMQ rồi chạy `MessageSender` | Chương trình không kết nối được tới cổng 5672 và báo lỗi ngoại lệ | Ném ngoại lệ `BrokerUnreachableException` | Producer phụ thuộc vào broker; broker tắt thì không thể gửi việc |

### 4.2. Phá thử `EduSubmit` (`AsyncQueueSubmissionSystem`)

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| :--- | :--- | :--- | :--- |
| **POST thiếu `answerText` (bắt buộc)** | Trước BT1: API không kiểm tra nên vẫn trả 202, sang worker bị lỗi `NullReferenceException`. Sau BT1: API chặn và trả `400` | Trước khi validate: trả `202`, worker lỗi trước khi ACK làm `Unacked = 1` kẹt mãi. Sau khi thêm kiểm tra BT1: trả `400 Bad Request` (`studentId va answerText la bat buoc.`), không đẩy vào queue | Cần kiểm tra hợp lệ ở cửa vào API (và xử lý `nack requeue:false` ở worker) để tránh thông điệp độc (poison message) |
| **POST JSON hỏng `{ abc`** | Minimal API không parse được JSON nên từ chối với mã `400` | Trả `400 Bad Request`, hàng đợi `Ready` không tăng | ASP.NET Core từ chối ngay khi đọc body, chưa chạy vào handler publish |
| **POST `priority = 9` (BT1)** | API từ chối vì `priority` chỉ nhận `1..3` | Trả `400 Bad Request` (`priority chi nhan 1 (thuong), 2 (cao), 3 (khan).`), không vào queue | Kiểm tra điều kiện `request.Priority is < 1 or > 3` trước khi gọi `PublishAsync` |
| **Tắt RabbitMQ rồi POST** | API không gửi được sang broker nên trả lỗi máy chủ `500` | Trả `500 Internal Server Error` (`BrokerUnreachableException`) | Tách rời được API với Worker nhưng cả hai vẫn phụ thuộc vào broker RabbitMQ |
| **Tắt `Grading.Worker` rồi POST 3 bài** | API vẫn nhận bài bình thường (202), 3 bài nằm chờ trong RabbitMQ | Cả 3 lần trả `202 Accepted` (~10 ms), tab Queues hiện `Ready = 3`; bật worker lại thì chấm đủ 3 bài | Tách rời thời gian nhờ hàng đợi trung gian |

---

## 5. Ảnh kết quả chạy (`AnhKetQua/`)

### 01. Build 0 lỗi (`TaskQueueDemo` & `AsyncQueueSubmissionSystem`)
![01 build 0 lỗi](AnhKetQua/01_build_0_loi.png)

### 02. `MessageSender` và `TaskProcessor` (chia việc, ưu tiên, `ack`/`nack`)
![02 MessageSender và TaskProcessor](AnhKetQua/02_messagesender_taskprocessor.png)

### 03. `POST /api/submissions` trả `202 Accepted`
![03 POST trả 202](AnhKetQua/03_post_202.png)

### 04. `Grading.Worker` in `"Da cham"`
![04 Grading.Worker in Da cham](AnhKetQua/04_grading_worker_da_cham.png)

### 05. Trang RabbitMQ Queues (`Ready` / `Unacked`)
![05 RabbitMQ Queues Ready Unacked](AnhKetQua/05_rabbitmq_queues_ready_unacked.png)

### 06. BT1: `priority = 3` trả `202`, `priority = 9` trả `400`, Worker in `priority`
![06 BT1 priority 400 202](AnhKetQua/06_bt1_priority_400_202.png)

### 07. Kết quả chạy `requests.http` đủ 6+ ca
![07 kết quả requests.http đủ 6 ca](AnhKetQua/07_requests_http_du_6_ca.png)

### 08. Các ca phá thử & BT2 (3 worker / 10 bài)
![08 các ca phá thử và BT2](AnhKetQua/08_pha_thu_va_bt2.png)
