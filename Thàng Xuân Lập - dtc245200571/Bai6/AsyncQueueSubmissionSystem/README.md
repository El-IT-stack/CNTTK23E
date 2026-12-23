# AsyncQueueSubmissionSystem – EduSubmit Chấm Bài Nền với RabbitMQ (Bài 6 – Phần 3)

- **Sinh viên thực hiện:** Thàng Xuân Lập
- **Mã sinh viên:** `dtc245200571`
- **Tài khoản GitHub:** `dtc245200571-ship-it`
- **Học phần:** Phát triển ứng dụng phân tán – Bài 6 (PI 6.3 · Tiết 4–5)

---

## 1. Mục tiêu và lý do API trả về `202 Accepted`

Trong Bài 5 (gRPC đồng bộ), `Submission.GrpcApi` gọi `Grading.GrpcService` và chờ chấm xong mới trả `200 OK`, khiến người dùng phải chờ trọn thời gian chấm (2 giây đến vài phút) và nộp bài thất bại (`503`) nếu dịch vụ chấm tắt.

Ở Bài 6 (`AsyncQueueSubmissionSystem`), việc **tiếp nhận bài** và **chấm bài** được tách bằng hàng đợi RabbitMQ `edusubmit.grading.jobs`:

- **`POST /api/submissions` chỉ làm 3 việc:** cấp `submissionId`, đẩy `GradingJobMessage` vào RabbitMQ và trả về **`202 Accepted`** kèm `Location` và `statusUrl` (`/api/submissions/{id}`), trạng thái ban đầu là `"Processing"`.
- **`202 Accepted` đúng ngữ nghĩa HTTP:** cho máy khách biết máy chủ **đã tiếp nhận hợp lệ** yêu cầu nhưng **quá trình xử lý nặng đang diễn ra ở nền**, máy khách có thể tra cứu lại sau theo `statusUrl` (khác với `200 OK` là đã xong và trả kết quả ngay).
- **Tách rời thời gian:** nếu `Grading.Worker` đang tắt, bài nộp vẫn được nhận `202` và nằm chờ bền vững trong RabbitMQ (`durable: true`, `Persistent = true`); khi Worker bật lại sẽ chấm tiếp không mất bài nào.

---

## 2. Kiến trúc và luồng xử lý 5 bước

```text
  [1] POST /api/submissions
+----------+ --------------------> +--------------------+     [3] BasicPublishAsync     +-----------------------------+
| Sinh viên|                       |   Submission.Api   | ----------------------------> |        RabbitMQ :5672       |
| (Client) | <-------------------- |  (Producer :5000)  |  queue: edusubmit.grading.jobs|  durable=true, Persistent   |
+----------+   [2] 202 Accepted    +--------------------+                               +--------------+--------------+
              {"status":"Processing",                                                                  |
               "statusUrl":"/api/submissions/1001"}                                        [4] deliver | (autoAck: false)
                                                                                                       v
                                                                                        +-----------------------------+
                                                                                        |        Grading.Worker       |
                                                                                        |  (Console Consumer, 2s/bài) |
                                                                                        +--------------+--------------+
                                                                                                       |
                                                                                                       v
                                                                                        [5] Chấm xong -> BasicAckAsync
                                                                                            Broker xóa thông điệp
```

1. Sinh viên gửi `POST /api/submissions` tới `Submission.Api` (`http://localhost:5000`).
2. `Submission.Api` kiểm tra hợp lệ đầu vào (BT1), cấp `submissionId` từ `SubmissionStore` (bắt đầu từ `1001` với `ConcurrentDictionary` + `Interlocked.Increment`) và trả ngay `202 Accepted`.
3. Trước khi trả `202`, `RabbitMqPublisher` tuần tự hóa `GradingJobMessage` sang JSON UTF-8 và gửi vào queue `edusubmit.grading.jobs`.
4. `Grading.Worker` nhận thông điệp qua `AsyncEventingBasicConsumer` (`BasicConsumeAsync(..., autoAck: false)` với `prefetchCount = 1`).
5. Worker chấm điểm dựa trên độ dài `AnswerText` (`>= 80`: 10, `>= 40`: 8, `>= 12`: 6, `< 12`: 3), mô phỏng xử lý `2s` rồi mới gọi `BasicAckAsync` để RabbitMQ xóa thông điệp.

> **Lưu ý phạm vi Bài 6 (luồng một chiều):** Bài 6 tập trung vào hàng đợi một chiều từ API sang Worker, nên sau khi Worker chấm xong và in log, `GET /api/submissions/{id}` vẫn trả `"Processing"`. Để cập nhật trạng thái `"Graded"` kèm điểm về API, có thể mở rộng thêm endpoint `PUT /api/submissions/{id}/result` cho Worker gọi lại, hoặc phát sự kiện `SubmissionGraded` qua `fanout` exchange ở Bài 7.

Queue dùng `x-max-priority = 3` và publisher gắn thuộc tính AMQP `Priority` (1–3), vì vậy RabbitMQ có thể giao bài ưu tiên cao trước các bài ưu tiên thấp đang chờ. Nếu queue `edusubmit.grading.jobs` cũ chưa có tham số này, chỉ khi queue rỗng và không có consumer, xóa queue trước khi chạy API/Worker để khai báo lại.

---

## 3. Cấu trúc thư mục

```text
AsyncQueueSubmissionSystem/
├── .gitignore
├── AsyncQueueSubmissionSystem.slnx
├── requests.http
├── README.md
└── src/
    ├── EduSubmit.Contracts/
    │   ├── EduSubmit.Contracts.csproj
    │   └── Messages.cs               # MessagingNames.GradingQueue + 4 record (có Priority cho BT1)
    ├── Submission.Api/
    │   ├── Submission.Api.csproj     # Web API, RabbitMQ.Client 7.2.2
    │   ├── Properties/launchSettings.json
    │   ├── appsettings.json          # Urls: http://localhost:5000, RabbitMq:HostName
    │   ├── SubmissionStore.cs        # ConcurrentDictionary + Interlocked.Increment (1001+)
    │   ├── RabbitMqPublisher.cs      # Khai báo queue durable + BasicPublishAsync (Persistent=true)
    │   └── Program.cs                # GET /, POST /api/submissions (202/400), GET /api/submissions/{id}
    └── Grading.Worker/
        ├── Grading.Worker.csproj     # Console App, RabbitMQ.Client 7.2.2
        └── Program.cs                # Consumer bất đồng bộ, chấm 2s, BasicQos(1), ACK/NACK & Ctrl+C
```

---

## 4. Cách chạy hệ thống (3 cửa sổ)

### Cửa sổ 1 – RabbitMQ Broker

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Trang quản trị: <http://localhost:15672> (`guest` / `guest`).

### Cửa sổ 2 – `Submission.Api` (cổng 5000)

```powershell
cd C:\Users\admin\Desktop\bai6\AsyncQueueSubmissionSystem
dotnet build AsyncQueueSubmissionSystem.slnx
dotnet run --project src/Submission.Api
```

### Cửa sổ 3 – `Grading.Worker`

```powershell
cd C:\Users\admin\Desktop\bai6\AsyncQueueSubmissionSystem
dotnet run --project src/Grading.Worker
```

Chạy nhiều Worker cạnh tranh (BT2):

```powershell
# Cửa sổ 3
$env:WORKER_NAME="W1"; dotnet run --project src/Grading.Worker
# Cửa sổ 4
$env:WORKER_NAME="W2"; dotnet run --project src/Grading.Worker
# Cửa sổ 5
$env:WORKER_NAME="W3"; dotnet run --project src/Grading.Worker
```

---

## 5. Giải thích `Ready` / `Unacked` & Kết quả bài tập BT1–BT4

### Ý nghĩa `Ready` và `Unacked`

- **`Ready`:** Số bài đã vào hàng đợi `edusubmit.grading.jobs` và đang chờ Worker rảnh lấy đi chấm. Khi **tắt Worker** và nộp 3 bài (`SV101..SV103`), RabbitMQ ghi nhận `Ready = 3, Unacked = 0, Consumers = 0`. Khi bật `W1`, cả 3 bài được chấm lần lượt mỗi bài 2 giây (`1001 -> score=3`, `1002 -> score=8`, `1003 -> score=10`), hàng đợi về `Ready = 0, Unacked = 0`.
- **`Unacked`:** Số bài đã được giao cho Worker nhưng Worker **chưa xác nhận (`BasicAckAsync`)**. Khi có 3 Worker cùng chạy (`prefetchCount = 1`) và nộp 10 bài, ở thời điểm giữa chừng RabbitMQ ghi nhận `Ready = 4, Unacked = 3, Consumers = 3` (mỗi Worker giữ đúng 1 bài chưa xong). Khi chấm hết, cả `Ready` và `Unacked` đều về `0`.

### BT1 (bắt buộc): Thêm `Priority` và kiểm tra đầu vào

- Đã thêm `int Priority = 1` ở cuối `SubmitAssignmentRequest` và `GradingJobMessage` trong [Messages.cs](src/EduSubmit.Contracts/Messages.cs) để giữ tương thích mặc định `= 1`.
- Trong `Submission.Api`:
  - `POST` thiếu `answerText` hoặc `studentId` → `400 Bad Request`: `{"error":"studentId va answerText la bat buoc."}`
  - `POST` với `priority = 9` → `400 Bad Request`: `{"error":"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."}`
  - `POST` hợp lệ `priority = 1, 2, 3` → `202 Accepted`; `Grading.Worker` in log kèm `priority=...`:
    `[10:31:34] [W1] Da cham submission 1003: score=10, student=SV103, priority=3 (tong 3)`

### BT2: Ba Worker `W1`, `W2`, `W3` chấm 10 bài (`1004..1013`)

Chạy đồng thời 3 tiến trình `Grading.Worker` và gửi 10 bài nộp liên tiếp; tổng thời gian hoàn thành **8.25 giây** (thay vì ~20 giây nếu chỉ chạy 1 Worker):

| Worker | Danh sách `submissionId` đã chấm | Số bài |
|---|---|---|
| `W1` | `1004, 1007, 1010, 1013` | 4 |
| `W2` | `1005, 1008, 1011` | 3 |
| `W3` | `1006, 1009, 1012` | 3 |
| **Tổng** | **10 bài phân biệt, không trùng lặp** | **10** |

**Giải thích:** Mô hình **Competing Consumers** trên cùng một hàng đợi `edusubmit.grading.jobs` kết hợp `BasicQosAsync(prefetchCount: 1)` giúp mỗi thông điệp chỉ được giao cho đúng một Worker đang rảnh, nhờ đó mở rộng năng lực chấm chỉ bằng cách bật thêm Worker mà không sửa `Submission.Api`.

### BT3: Tắt Worker trước khi ACK (`GIAO LAI`)

Thử nghiệm thực tế với `W1` (`GRADING_DELAY_SECONDS=6`) nhận bài `#1014` (`SV777`) và bị ngắt tiến trình (kill) giữa lúc đang chấm:

| Thời điểm | `Ready` | `Unacked` | `Consumers` | Quan sát log |
|---|---:|---:|---:|---|
| `W1` đang giữ bài `#1014` chưa ACK | 0 | 1 | 1 | `[W1] Nhan #1014 (priority=1), cham 6s...` |
| Ngay sau khi kill `W1` | 1 | 0 | 0 | Broker thấy kết nối đóng trước ACK nên trả `#1014` về `Ready` |
| Bật `W2` xử lý tiếp | 0 | 0 | 1 | `[W2] Nhan #1014 (priority=1) GIAO LAI, cham 2s...` → `[W2] Da cham submission 1014: score=8, student=SV777, priority=1 (tong 1)` |

### BT4: Nếu `Notification.Worker` nghe CÙNG hàng đợi `edusubmit.grading.jobs`

- **Hiện tượng:** RabbitMQ áp dụng cơ chế *Competing Consumers* cho mọi consumer đăng ký cùng một queue. Do đó `Grading.Worker` và `Notification.Worker` sẽ **chia nhau thông điệp** (ví dụ `Notification.Worker` lấy mất một phần số bài rồi chỉ ghi log/gửi thông báo và ACK, khiến các bài đó **không bao giờ được `Grading.Worker` chấm** và trạng thái bài trên API mãi kẹt ở `"Processing"`).
- **Đề xuất cách sửa (Bài 7):** Tách tách biệt hàng đợi công việc và sự kiện:
  1. `Submission.Api` vẫn gửi lệnh chấm bài vào queue riêng `edusubmit.grading.jobs` (chỉ có các `Grading.Worker` lắng nghe để chia tải).
  2. Sau khi chấm xong, `Grading.Worker` phát sự kiện `SubmissionGraded` lên một **`fanout` exchange** (ví dụ `edusubmit.events`).
  3. Mỗi dịch vụ khác nhau (`Notification.Worker`, `AuditLog.Worker`, SignalR Service) tự khai báo **hàng đợi riêng** của mình và bind vào `fanout` exchange đó để mọi bên đều nhận đủ bản sao sự kiện mà không cướp việc của nhau.

**Trạng thái BT4:** Phần này hiện là phân tích/đề xuất trong README; `Notification.Worker`, fanout exchange và luồng sự kiện sau chấm bài chưa được triển khai.

---

## 6. Bảng Phá thử (tối thiểu 4 ca, kiểm thử thực tế)

| Thao tác | Dự đoán | Kết quả thật quan sát được | Giải thích |
|---|---|---|---|
| `POST /api/submissions` thiếu `answerText` (bắt buộc) | API từ chối dữ liệu rỗng trước khi gửi RabbitMQ | HTTP `400 Bad Request`: `{"error":"studentId va answerText la bat buoc."}`, hàng đợi không tăng | Đã kiểm tra `IsNullOrWhiteSpace(request.AnswerText)` ở đầu endpoint trong BT1 nên không đẩy rác vào queue |
| `POST /api/submissions` với `priority = 9` | API từ chối mức ưu tiên ngoài `1..3` | HTTP `400 Bad Request`: `{"error":"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."}` | Endpoint kiểm tra `request.Priority is < 1 or > 3` trước khi tạo `GradingJobMessage` |
| `POST /api/submissions` gửi JSON hỏng `{ abc` | Minimal API từ chối ngay khi đọc body | HTTP `400 Bad Request`, không gọi `RabbitMqPublisher` | ASP.NET Core model binding parse JSON thất bại trước khi vào handler |
| Kill `W1` giữa lúc đang chấm `#1014` chưa ACK | Broker trả bài về `Ready` và giao lại cho Worker khác | `Unacked=1` chuyển về `Ready=1`; khi bật `W2` nhận lại với cờ `GIAO LAI` và chấm xong (`score=8`) | `autoAck: false` đảm bảo ngữ nghĩa *at-least-once*, không mất bài khi Worker sập giữa chừng |
| `GET /api/submissions/9999` (mã không tồn tại) | API không tìm thấy trong `SubmissionStore` | HTTP `404 Not Found` | `SubmissionStore.GetStatus(9999)` trả `null` → `Results.NotFound()` |
