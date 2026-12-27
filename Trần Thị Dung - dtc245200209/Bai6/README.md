# Bài 6: Xử lý bất đồng bộ với Hàng đợi (RabbitMQ) và Worker Service

- **Sinh viên:** Trần Thị Dung
- **MSSV:** `dtc245200209`
- **Lớp:** CNTT K23E – Phát triển ứng dụng phân tán

---

## 1. Cấu trúc thư mục & Lệnh chạy

Đủ 4 project chính (`MessageSender`, `TaskProcessor`, `Submission.Api`, `Grading.Worker`) cùng 2 thư viện hợp đồng (`Messaging.Contracts`, `EduSubmit.Contracts`):

```text
Bai6/
├── .gitignore                        # Bỏ bin/, obj/, .vs/
├── README.md
├── requests.http                     # 9 ca kiểm thử (mỗi request có dòng # Mong đợi:)
├── anh/                              # Ảnh minh chứng chụp cửa sổ thật (CD1, CD2, PT1..PT4)
│   ├── CD1.png
│   ├── CD2.png
│   ├── PT1.png
│   ├── PT2.png
│   ├── PT3a.png
│   ├── PT3b.png
│   ├── PT4a.png
│   └── PT4b.png
├── TaskQueueDemo/
│   ├── TaskQueueDemo.slnx
│   └── src/
│       ├── Messaging.Contracts/      # QueueNames ("demo.task.queue") + TaskMessage
│       ├── MessageSender/            # Producer gửi công việc vào RabbitMQ
│       └── TaskProcessor/            # Worker Service (BackgroundService, prefetch, ack/nack)
└── AsyncQueueSubmissionSystem/
    ├── AsyncQueueSubmissionSystem.slnx
    ├── requests.http
    └── src/
        ├── EduSubmit.Contracts/      # MessagingNames ("edusubmit.grading.jobs") + 4 record (có Priority)
        ├── Submission.Api/           # Web API cổng 5000 (Producer)
        └── Grading.Worker/           # Console Consumer chấm bài nền 2s
```

### Lệnh chạy nhanh

```powershell
# 1. Bật RabbitMQ (Docker)
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management

# 2. Build 2 solution (0 lỗi)
dotnet build TaskQueueDemo/TaskQueueDemo.slnx
dotnet build AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx

# 3. Chạy TaskQueueDemo
dotnet run --project TaskQueueDemo/src/MessageSender -- 5
dotnet run --project TaskQueueDemo/src/TaskProcessor

# 4. Chạy EduSubmit (Submission.Api cổng 5000 + Grading.Worker)
dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api
$env:WORKER_NAME="W1"; dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
```

---

## 2. Giải thích (3 câu hỏi trọng tâm)

### Câu 1: Vì sao API trả `202 Accepted` thay vì `200 OK`? Hàng đợi có làm chấm bài nhanh hơn không?
- **Đồng bộ (Bài 5 – gRPC):** Khi sinh viên nộp bài, `Submission.Api` gọi sang dịch vụ chấm và đứng chờ suốt 2 giây rồi mới trả `200 OK` (tổng thời gian chờ ~2.018 ms). Khi đông sinh viên nộp cùng lúc sát hạn chót, kết nối HTTP và thread bị giữ chặt, dễ nghẽn hoặc timeout.
- **Bất đồng bộ (Bài 6 – RabbitMQ):** `POST /api/submissions` chỉ làm 3 việc nhẹ: cấp `submissionId` (trạng thái `"Processing"`), đóng gói `GradingJobMessage` (JSON) đưa vào hàng đợi `edusubmit.grading.jobs`, rồi lập tức trả **`202 Accepted`** kèm `Location` và `statusUrl` sau **≈ 10 ms**.
- **Hàng đợi KHÔNG làm thuật toán chấm một bài nhanh hơn:** Mỗi bài bên `Grading.Worker` vẫn mất nguyên 2 giây (`Task.Delay(2s)`). Hàng đợi chỉ dời thời gian chờ ra khỏi luồng HTTP sang tiến trình nền. Muốn chấm tổng 10 bài nhanh hơn (tăng thông lượng), phải chạy nhiều worker song song.

**Luồng xử lý 5 bước của EduSubmit:**

```mermaid
flowchart LR
    C["Sinh viên (Client)"] -->|"① POST /api/submissions (HTTP đồng bộ)"| API["Submission.Api :5000 (Producer)"]
    API -->|"② 202 Accepted + submissionId + statusUrl (~10ms)"| C
    API -->|"③ BasicPublishAsync (JSON, Persistent=true)"| Q["RabbitMQ :5672\nedusubmit.grading.jobs (durable: true)"]
    Q -->|"④ BasicConsumeAsync / Deliver (bất đồng bộ)"| W["Grading.Worker (Consumer)"]
    W -->|"⑤ Chấm 2s -> in kết quả -> BasicAckAsync"| Q
```

### Câu 2: Dịch vụ chấm bài (`Grading.Worker`) tắt 10 phút khi sinh viên nộp bài — bài nộp đi đâu, có mất không?
- Đây là đặc tính **tách rời thời gian (temporal decoupling)**: bên gửi (`Submission.Api`) và bên nhận (`Grading.Worker`) không cần chạy cùng lúc.
- Khi `Grading.Worker` tắt nhưng RabbitMQ còn chạy, `Submission.Api` vẫn nhận bài bình thường và trả `202 Accepted`. Toàn bộ bài nộp được giữ an toàn trong hàng đợi `edusubmit.grading.jobs` ở trạng thái **`Ready`** (đang chờ được giao). Khi bật lại `Grading.Worker`, các bài tồn tự động được lấy ra chấm tiếp mà **không mất bài nào**.
- **Không mất ngay cả khi broker khởi động lại** nhờ 2 cơ chế:
  1. `durable: true` khi khai báo hàng đợi (`QueueDeclareAsync`): lưu định nghĩa hàng đợi xuống đĩa.
  2. `Persistent = true` trên `BasicProperties` khi publish: ghi nội dung thông điệp xuống đĩa.
- **Ý nghĩa `Ready` vs `Unacked`:** `Ready` là số việc đang xếp hàng chưa giao; `Unacked` là số việc đã giao cho worker đang chấm nhưng chưa gọi `BasicAckAsync`.

### Câu 3: Chạy 3 `Grading.Worker` cùng lúc và gửi 10 bài — mỗi bài chấm mấy lần, ai chấm bài nào, worker sập giữa chừng thì sao?
- **Competing Consumers (các bên tiêu thụ cạnh tranh):** 3 worker cùng lắng nghe chung hàng đợi `edusubmit.grading.jobs`. Mỗi bài chỉ được giao cho **đúng 1 worker**, không bị trùng. Nhờ cấu hình `BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false)`, mỗi worker chỉ cầm tối đa 1 việc chưa xong nên RabbitMQ chia đều theo tốc độ thật (10 bài → tỷ lệ **4 / 3 / 3**, giảm tổng thời gian từ ~20s xuống ~8s mà không cần sửa API).
- **Worker sập giữa chừng:** Vì đặt `autoAck: false` và chỉ gọi `BasicAckAsync` sau khi chấm xong, bài đang chấm nằm ở trạng thái `Unacked = 1`. Nếu worker bị tắt đột ngột trước khi ACK, kết nối TCP đóng → RabbitMQ lập tức đưa bài từ `Unacked` quay về `Ready = 1` và giao lại cho worker khác kèm cờ `ea.Redelivered = true` (**`GIAO LAI`**), đảm bảo ngữ nghĩa **at-least-once**.
- **Mở rộng BT4 (`Notification.Worker` nghe cùng hàng đợi):** Nếu cho `Notification.Worker` nghe chung queue `edusubmit.grading.jobs`, hai dịch vụ sẽ **tranh nhau lấy bài** (chia việc), làm các bài bị `Notification.Worker` lấy mất không được chấm và kẹt `Processing`. Cách sửa đúng là dùng **`fanout` exchange** (Bài 7), mỗi dịch vụ bind một hàng đợi riêng (`edusubmit.notification.queue`, `edusubmit.audit.queue`) để mọi bên cùng nhận bản sao sự kiện.

---

## 3. Ảnh minh chứng chạy đúng (`CD1`, `CD2`)

- **`CD1` – Chạy đúng terminal `Submission.Api` (cổng 5000), `Grading.Worker` (in `"Da cham"` kèm `priority`) và `TaskQueueDemo`:**

![CD1](anh/CD1.png)

- **`CD2` – Trang quản trị RabbitMQ (`http://localhost:15672` tab Queues thấy `Ready`, `Unacked`) và kết quả chạy `requests.http`:**

![CD2](anh/CD2.png)

---

## 4. Bảng Phá thử (4 ca bắt buộc có ảnh minh chứng `PT1`–`PT4`)

| Mã ca | Thao tác phá thử | Dự đoán trước khi chạy | Kết quả thật | Giải thích | Ảnh minh chứng |
| :---: | :--- | :--- | :--- | :--- | :--- |
| **PT1** | Gửi `POST /api/submissions` **thiếu `answerText`** | API không kiểm tra trường `answerText` nên vẫn trả `202` và đẩy vào hàng đợi; sang `Grading.Worker` gọi `answerText.Trim()` sẽ bị lỗi `NullReferenceException` trước khi ACK | API trả `202 Accepted`; `Grading.Worker` báo lỗi `NullReferenceException` và chưa ACK → tab Queues hiện **`Unacked = 1`** bị kẹt | Thiếu kiểm tra đầu vào ở API kết hợp lỗi xảy ra trước `BasicAckAsync` làm thông điệp kẹt ở trạng thái `Unacked` (poison message) | ![PT1](anh/PT1.png) |
| **PT2** | **Tắt RabbitMQ** (`docker stop edusubmit-rabbitmq`) rồi gửi `POST /api/submissions` | API không mở được kết nối TCP tới cổng `5672` nên trả lỗi máy chủ `500` | API trả **`500 Internal Server Error`** kèm ngoại lệ `BrokerUnreachableException` | Hàng đợi tách rời API khỏi Worker nhưng cả hai vẫn phụ thuộc vào broker RabbitMQ; broker là thành phần phải vận hành cẩn thận | ![PT2](anh/PT2.png) |
| **PT3** | Đặt `GRADING_DELAY_SECONDS=10`, nộp 1 bài cho `W1`; **tắt `W1` giữa lúc đang chấm** (chưa ACK), sau đó **bật `W2`** | Khi `W1` đang chấm: `Unacked = 1`. Khi tắt `W1`: bài quay về `Ready = 1`. Bật `W2`: `W2` nhận lại bài với cờ `GIAO LAI` và chấm xong | Đúng như dự đoán: `W1` đang giữ `Unacked = 1` → tắt `W1` về `Ready = 1` → bật `W2` in **`GIAO LAI`** rồi chấm xong và ACK về `0` | Nhờ `autoAck: false` và ACK sau khi chấm xong, broker tự thu hồi tin nhắn chưa xác nhận khi kết nối worker đóng (at-least-once) | ![PT3a](anh/PT3a.png)<br>![PT3b](anh/PT3b.png) |
| **PT4** | **Tắt `Grading.Worker`**, gửi liên tiếp **3 bài** (`POST /api/submissions`), xem tab Queues, rồi **bật lại `Grading.Worker`** | Cả 3 lần POST đều trả `202 Accepted` (~10 ms), tab Queues hiện `Ready = 3`; khi bật worker lại thì cả 3 bài được chấm lần lượt và `Ready` về `0` | Cả 3 lần trả `202 Accepted`, tab Queues hiện **`Ready = 3, Unacked = 0`**; bật lại worker thì in đủ 3 dòng `"Da cham"` và hàng đợi về **`Ready = 0, Unacked = 0`** | Chứng minh đặc tính **tách rời thời gian**: hàng đợi lưu giữ bài nộp khi worker tạm dừng, bật lại tự động xử lý tiếp không mất bài | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |

---

## 5. Phần nâng cao (BT1 & BT2)

- **BT1 (`Priority` 1..3):** Đã thêm `int Priority = 1` vào cuối `SubmitAssignmentRequest` và `GradingJobMessage`; `Submission.Api` kiểm tra `priority` ngoài khoảng `1..3` (ví dụ `priority = 9`) trả `400 Bad Request`; `priority = 3` trả `202 Accepted` và `Grading.Worker` in `priority=3` cùng điểm số.
- **BT2 (3 `Grading.Worker` chạy cùng lúc với 10 bài nộp `#1003`–`#1012`):**

| Worker | Các bài đã chấm (`SubmissionId`) | Số bài |
| :---: | :--- | :---: |
| **W1** | `1003`, `1006`, `1009`, `1012` | **4** |
| **W2** | `1004`, `1007`, `1010` | **3** |
| **W3** | `1005`, `1008`, `1011` | **3** |
| **Tổng** | **10 bài, không trùng bài nào** | **10** |
