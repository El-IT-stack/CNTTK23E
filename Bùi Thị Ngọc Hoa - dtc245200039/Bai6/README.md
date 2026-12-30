# Bài 6: Xử lý bất đồng bộ với Hàng đợi (RabbitMQ) và Worker Service

- **Sinh viên:** Bùi Thị Ngọc Hoa
- **Mã sinh viên:** `dtc245200039`
- **Lớp:** CNTT K23E – Môn Phát triển ứng dụng phân tán

---

## 1. Cấu trúc thư mục (đủ 4 project chính + 2 thư viện hợp đồng)

```text
Bùi Thị Ngọc Hoa - dtc245200039/Bai6/
├── .gitignore
├── README.md
├── anh/                                 # Ảnh minh chứng chạy đúng (CD1, CD2) & phá thử (PT1–PT4)
├── TaskQueueDemo/                       # Phần 1: Demo RabbitMQ + Worker Service
│   ├── TaskQueueDemo.slnx
│   └── src/
│       ├── Messaging.Contracts/         # Hợp đồng dùng chung (QueueNames, TaskMessage)
│       ├── MessageSender/               # Project 1: Producer (console) gửi việc + Priority
│       └── TaskProcessor/               # Project 2: Consumer (Worker Service) prefetch, ack/nack
└── AsyncQueueSubmissionSystem/          # Phần 2: EduSubmit chấm bài nền
    ├── AsyncQueueSubmissionSystem.slnx
    ├── requests.http                    # 9 ca kiểm thử (có dòng # Mong đợi)
    └── src/
        ├── EduSubmit.Contracts/         # Hợp đồng dùng chung (MessagingNames, 4 record + Priority)
        ├── Submission.Api/              # Project 3: Web API (cổng 5000) trả 202 Accepted, validate Priority 1..3
        └── Grading.Worker/              # Project 4: Consumer chấm bài nền 2 giây, prefetch=1, GIAO LAI
```

---

## 2. Lệnh build và chạy

```powershell
# Cửa sổ 1: Chạy RabbitMQ (AMQP 5672, giao diện quản trị http://localhost:15672 - guest/guest)
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management

# Build 2 solution (0 lỗi)
dotnet build TaskQueueDemo/TaskQueueDemo.slnx
dotnet build AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx

# Chạy TaskQueueDemo
dotnet run --project TaskQueueDemo/src/TaskProcessor
dotnet run --project TaskQueueDemo/src/MessageSender -- 5 "Cham bai" 3

# Chạy AsyncQueueSubmissionSystem (EduSubmit)
# Cửa sổ 2: API (http://localhost:5000)
dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api
# Cửa sổ 3: Grading.Worker (có thể đặt WORKER_NAME và GRADING_DELAY_SECONDS)
$env:WORKER_NAME="W1"; dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
```

---

## 3. Trả lời 3 câu giải thích

### Câu 1: Vì sao `POST /api/submissions` trả `202 Accepted` thay vì `200 OK`? Việc chấm bài có nhanh hơn không? Sơ đồ luồng 5 bước

- **`202 Accepted` khác `200 OK` ở chỗ:**
  - Ở Bài 5 (gRPC đồng bộ), `Submission.GrpcApi` gọi `Grading.GrpcService` và **chờ** chấm xong (2 giây) mới trả `200 OK` kèm điểm số. Máy khách bị chặn suốt thời gian chấm.
  - Ở Bài 6 (hàng đợi bất đồng bộ), `Submission.Api` chỉ làm 3 việc rất nhanh (~10 ms): cấp `submissionId`, đẩy `GradingJobMessage` vào hàng đợi `edusubmit.grading.jobs`, rồi trả ngay **`202 Accepted`** kèm header `Location` và `statusUrl` (`"status": "Processing"`). `202 Accepted` mang đúng ngữ nghĩa HTTP: *yêu cầu đã được tiếp nhận, nhưng quá trình xử lý chưa hoàn tất, máy khách hãy hỏi lại sau*.
- **Việc chấm bài có nhanh hơn không?**
  - **Không.** Thời gian chấm một bài vẫn là 2 giây; hàng đợi chỉ **dời thời gian chờ ra khỏi kết nối HTTP** sang tiến trình nền (`Grading.Worker`), giúp API phản hồi nhanh và không bị nghẽn luồng chính.
- **Sơ đồ luồng 5 bước (phân biệt đồng bộ / bất đồng bộ):**

```text
[Sinh viên / Client]
   │  (1) HTTP POST /api/submissions          ── Đồng bộ (≈ 10 ms)
   ▼
[Submission.Api :5000 (Producer)]
   │  (2) Trả ngay 202 Accepted + statusUrl   ── Đồng bộ
   │  (3) BasicPublishAsync (JSON, Persistent)
   ▼
[RabbitMQ :5672 — Queue: edusubmit.grading.jobs]  ── Bộ đệm bất đồng bộ (tách rời thời gian)
   │  (4) Deliver (notify, autoAck: false, prefetch: 1)
   ▼
[Grading.Worker (Consumer — không mở cổng)]
      (5) Chấm bài 2 giây → In kết quả → BasicAckAsync (broker xóa thông điệp)
```

---

### Câu 2: Dịch vụ chấm bài tắt 10 phút đúng lúc 300 sinh viên nộp bài trước hạn — bài nộp đi đâu, có mất không? Ý nghĩa `Ready` / `Unacked`

- **Bài nộp đi đâu, có mất không?**
  - **Không mất.** Khác với Bài 5 (gRPC đồng bộ trả lỗi `503 Service Unavailable` khiến sinh viên không nộp được bài), ở Bài 6 khi `Grading.Worker` tắt, `Submission.Api` vẫn nhận cả 300 bài và trả `202 Accepted` bình thường.
  - Toàn bộ 300 thông điệp nằm chờ an toàn trong hàng đợi `edusubmit.grading.jobs` trên RabbitMQ nhờ cơ chế **tách rời thời gian (temporal decoupling)**, hàng đợi bền (`durable: true`) và thông điệp bền (`Persistent = true` ghi xuống đĩa). Khi `Grading.Worker` bật lại, nó tự động lấy từng bài ra chấm hết cho đến khi hàng đợi về `0`.
- **Ý nghĩa `Ready` và `Unacked` trên trang quản trị RabbitMQ (`http://localhost:15672` → tab Queues):**
  - **`Ready`:** số thông điệp đang nằm chờ trong hàng đợi, chưa được giao cho worker nào. (Ví dụ: tắt worker rồi nộp 3 bài → `Ready = 3, Unacked = 0`).
  - **`Unacked`:** số thông điệp broker đã giao cho worker đang xử lý nhưng **chưa nhận được `BasicAckAsync`** (do `autoAck: false`). Nếu worker sập giữa chừng trước khi ack, kết nối đóng lại → RabbitMQ tự động chuyển thông điệp từ `Unacked` quay về `Ready` và giao lại cho worker khác kèm cờ `Redelivered = true` (`GIAO LAI`), đảm bảo ngữ nghĩa **ít nhất một lần (at-least-once)**.

---

### Câu 3: Chạy 3 tiến trình `Grading.Worker` cùng lúc và gửi 10 bài (BT2) — mỗi bài chấm mấy lần, ai chấm bài nào? Và vấn đề BT4 (`Notification.Worker` nghe chung hàng đợi)

- **Cơ chế Competing Consumers (BT2):**
  - Khi 3 tiến trình `Grading.Worker` (`W1`, `W2`, `W3`) cùng lắng nghe hàng đợi `edusubmit.grading.jobs` với `BasicQosAsync(prefetchCount: 1)`, RabbitMQ chia đều 10 bài theo mô hình **competing consumers**: **mỗi bài chỉ được giao và chấm bởi ĐÚNG MỘT worker**, không bài nào bị trùng.
  - Tổng thời gian chấm 10 bài (mỗi bài 2 giây) giảm từ ~20 giây (1 worker) xuống còn ~7–8 giây (3 worker) mà **không cần sửa mã nguồn `Submission.Api`** (mở rộng độc lập).
- **Bảng phân phối kết quả chạy thật BT2 (3 worker, 10 bài `#1003`–`#1012`, commit `7a17acfe`):**

| Worker | Các bài đã chấm (`submissionId`) | Số bài | Ghi chú |
|---|---|---:|---|
| **W1** | `1003`, `1007`, `1011`, `1012` | 4 | Không trùng |
| **W2** | `1005`, `1008`, `1010` | 3 | Không trùng |
| **W3** | `1004`, `1006`, `1009` | 3 | Không trùng |
| **Tổng** | 10 bài (`1003`–`1012`) | **10** | Chia 4/3/3, thời gian ~8 giây |
- **Trả lời BT4 (`Notification.Worker` nghe chung hàng đợi `edusubmit.grading.jobs`):**
  - Nếu cho `Notification.Worker` lắng nghe **cùng** hàng đợi `edusubmit.grading.jobs` với `Grading.Worker`, RabbitMQ sẽ xem cả hai là competing consumers và **chia nhau thông điệp**. Hậu quả: những bài do `Notification.Worker` lấy mất sẽ không bao giờ đến `Grading.Worker` để chấm và bị kẹt trạng thái `Processing` mãi mãi.
  - **Đề xuất cách sửa (Fanout Exchange):** Không dùng chung 1 hàng đợi cho hai dịch vụ có nhiệm vụ khác nhau. Thay vào đó, sử dụng **Fanout Exchange** (ví dụ `edusubmit.events`): mỗi dịch vụ khai báo **hàng đợi riêng** (ví dụ `edusubmit.grading.jobs` cho `Grading.Worker` và `edusubmit.notifications` cho `Notification.Worker`) cùng bind vào exchange đó, để mỗi sự kiện được sao chép tới **tất cả** các hàng đợi cần nhận.

---

## 4. Ảnh minh chứng chạy đúng (`CD1`, `CD2`)

- **CD1:** Terminal chạy `Submission.Api` + `Grading.Worker` (và kiểm thử `requests.http` gồm 202, BT1 `priority=3` → 202, `priority=9` → 400):
  ![CD1](anh/CD1.png)
- **CD2:** Trang quản trị RabbitMQ (`http://localhost:15672` tab Queues hiển thị `Ready` / `Unacked`) cùng kết quả chạy `TaskQueueDemo` (`MessageSender` + `TaskProcessor`):
  ![CD2](anh/CD2.png)

---

## 5. Bảng phá thử (4 ca bắt buộc có ảnh minh chứng)

| Ca | Thao tác | Dự đoán trước khi chạy | Kết quả thật (khớp ảnh) | Giải thích | Ảnh minh chứng |
|---|---|---|---|---|---|
| **PT1** | Gửi `POST /api/submissions` thiếu trường `answerText` | API vẫn trả `202 Accepted` vì chưa kiểm tra `answerText`; worker chấm bài bị lỗi `NullReferenceException` trước khi gọi `BasicAckAsync` nên RabbitMQ giữ `Unacked = 1` | API trả `HTTP/1.1 202 Accepted` (`submissionId: 1017`); `W1` báo `LOI cham submission 1017: NullReferenceException` trước ack; RabbitMQ `edusubmit.grading.jobs` giữ `Ready = 0, Unacked = 1` kẹt mãi | API không kiểm tra đầu vào `answerText`; trong `Grading.Worker`, `answerText.Trim().Length` ném `NullReferenceException` trước `BasicAckAsync` nên broker không xóa thông điệp, `Unacked = 1` kẹt mãi | ![PT1](anh/PT1.png) |
| **PT2** | Tắt RabbitMQ (`docker stop edusubmit-rabbitmq`) rồi gửi `POST /api/submissions` | API không kết nối được tới broker cổng 5672, ném `BrokerUnreachableException` và trả `500 Internal Server Error` | API trả `HTTP/1.1 500 Internal Server Error` kèm `RabbitMQ.Client.Exceptions.BrokerUnreachableException: None of the specified endpoints were reachable` (cổng `127.0.0.1:5672`) | Tách rời được `Grading.Worker`, nhưng độ sẵn sàng của bước nhận bài phụ thuộc trực tiếp vào RabbitMQ broker | ![PT2](anh/PT2.png) |
| **PT3** | Đặt `GRADING_DELAY_SECONDS=10`, chạy `W1`, gửi 1 bài (`#1016`), tắt đột ngột `W1` giữa lúc đang chấm (`Unacked = 1`), sau đó bật `W2` | Khi `W1` tắt trước khi ack, thông điệp tự chuyển từ `Unacked = 1` về `Ready = 1`; khi `W2` bật sẽ nhận lại thông điệp có cờ `Redelivered` (in `GIAO LAI`) và chấm xong | Lúc `W1` đang chấm `#1016`: `Ready = 0, Unacked = 1` (PT3a). Tắt `W1`: hàng đợi chuyển `Ready = 1, Unacked = 0`; bật `W2`: in `[W2] Nhan #1016 (priority=1) GIAO LAI, cham 2s...` → `Da cham submission 1016: score=8`, hàng đợi về `Ready = 0, Unacked = 0` (PT3b) | Nhờ `autoAck: false`, broker chỉ xóa thông điệp sau khi nhận `BasicAckAsync`; khi kênh `W1` đóng đột ngột, broker trả việc về hàng đợi (`Ready`) và giao lại cho `W2` (at-least-once) | ![PT3a](anh/PT3a.png)<br>![PT3b](anh/PT3b.png) |
| **PT4** | Tắt hết `Grading.Worker`, gửi 3 bài liên tiếp qua `POST /api/submissions`, kiểm tra Queues, rồi bật lại `Grading.Worker` | Cả 3 lệnh POST trả `202 Accepted`, hàng đợi `edusubmit.grading.jobs` có `Ready = 3, Unacked = 0`; bật lại worker sẽ tự chấm đủ 3 bài và hàng đợi về `Ready = 0, Unacked = 0` | Cả 3 lệnh POST (`#1013`, `#1014`, `#1015`) trả `HTTP/1.1 202 Accepted`, `edusubmit.grading.jobs` có `Ready = 3, Unacked = 0, Consumers = 0` (PT4a). Bật lại `W1`: chấm đủ `#1013`, `#1014`, `#1015` (mỗi bài 2s, `score=8`), hàng đợi về `Ready = 0, Unacked = 0` (PT4b) | Hàng đợi đóng vai trò bộ đệm thời gian (temporal decoupling), giữ việc an toàn khi worker tạm dừng và xả dần khi worker hoạt động trở lại | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |
