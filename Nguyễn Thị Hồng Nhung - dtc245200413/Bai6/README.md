# Bài 6: Xử lý bất đồng bộ với hàng đợi RabbitMQ và Worker Service

- **Họ và tên:** Nguyễn Thị Hồng Nhung
- **MSSV:** DTC245200413
- **Môn học:** Phát triển ứng dụng phân tán — ICTU
- **Thư mục bài nộp:** `Bai6/` (`TaskQueueDemo/`, `AsyncQueueSubmissionSystem/`, `requests.http`, `anh/`, `README.md`)

---

## 1. Vì sao `POST /api/submissions` trả về `202 Accepted` thay vì `200 OK`?

Trong xử lý đồng bộ (như Bài 5 gọi gRPC trực tiếp), request nộp bài phải giữ kết nối HTTP chờ đến khi chấm xong mới trả kết quả (`200 OK`). Cách này lộ rõ 3 hạn chế:
1. **Liên kết chặt về thời gian:** Dịch vụ chấm tắt đúng lúc nộp thì request lỗi ngay.
2. **Không chịu được tải đột biến:** Khi nhiều sinh viên nộp dồn trước hạn chót, việc chấm chạy trực tiếp dễ làm quá tải hoặc nghẽn hệ thống.
3. **Việc dài làm nghẽn luồng chính:** Chấm bài mất vài giây đến vài phút giữ kết nối mở lâu, dễ timeout hoặc rớt kết nối giữa chừng.

Ở **Bài 6**, `Submission.Api` chỉ làm đúng 3 việc rồi phản hồi ngay:
- Cấp mã `submissionId` và đặt trạng thái ban đầu là `"Processing"`.
- Đóng gói `GradingJobMessage` (JSON) và gửi vào hàng đợi bền vững `edusubmit.grading.jobs` trên RabbitMQ.
- Trả về **`202 Accepted`** kèm `submissionId`, `"Processing"` và `statusUrl` (`/api/submissions/{id}`) chỉ sau khoảng $\approx 10\text{ ms}$.

Mã `202 Accepted` có nghĩa là **hệ thống đã tiếp nhận yêu cầu và đưa vào xử lý nền**, chưa có điểm ngay; client dùng `statusUrl` để hỏi lại trạng thái sau.

---

## 2. Luồng xử lý 5 bước của hệ thống (`AsyncQueueSubmissionSystem`)

```text
[1. Client POST] ──► [2. Submission.Api] ──► [3. RabbitMQ Queue] ──► [4. Grading.Worker] ──► [5. Client GET statusUrl]
```

1. **Client gửi bài (`POST /api/submissions`):** Gửi `SubmitAssignmentRequest` (`assignmentId`, `studentId`, `answerText`, `priority`) tới `Submission.Api`.
2. **API tiếp nhận & trả `202`:** `Submission.Api` tạo `submissionId` (trạng thái `"Processing"`), tạo `GradingJobMessage` và trả ngay `202 Accepted` + `statusUrl`.
3. **Đẩy thông điệp vào hàng đợi:** `RabbitMqPublisher` khai báo queue `edusubmit.grading.jobs` (`durable: true`) và publish payload JSON (`Persistent = true`) qua default exchange với `routingKey = "edusubmit.grading.jobs"`.
4. **Worker chấm bài nền (`Grading.Worker`):** Lắng nghe queue với `autoAck: false`, đọc message, giả lập chấm bài ($\approx 2\text{ s}$), in log `"Da cham submission..."` rồi mới gọi `BasicAckAsync` để broker xóa thông điệp.
5. **Client hỏi lại trạng thái (`GET /api/submissions/{id}`):** Kiểm tra trạng thái hiện tại qua `statusUrl` (trả `200 OK` nếu tồn tại, `404 Not Found` nếu không tồn tại).

---

## 3. Lệnh chạy hệ thống

### Bước 0: Khởi chạy RabbitMQ bằng Docker
```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```
Trang quản trị RabbitMQ: `http://localhost:15672` (tài khoản mặc định `guest` / `guest`).

### Chạy `TaskQueueDemo` (PI 6.2 — gửi và nhận thông điệp cơ bản)
```powershell
cd Bai6\TaskQueueDemo
dotnet build TaskQueueDemo.slnx
dotnet run --project src/MessageSender
dotnet run --project src/TaskProcessor
```

### Chạy `AsyncQueueSubmissionSystem` (PI 6.3 — đủ các thành phần)
Mở các terminal trong thư mục `Bai6\AsyncQueueSubmissionSystem`:

- **Build solution:**
  ```powershell
  dotnet build AsyncQueueSubmissionSystem.slnx
  ```
- **Terminal chạy `Submission.Api`:**
  ```powershell
  dotnet run --project src/Submission.Api
  ```
  *(Kiểm tra log cổng thực tế khi chạy, ví dụ `http://localhost:5246`, và đồng bộ biến `@baseUrl` trong `requests.http`).*
- **Terminal chạy `Grading.Worker`:**
  ```powershell
  dotnet run --project src/Grading.Worker
  ```

---

## 4. Ý nghĩa trạng thái `Ready` và `Unacked` trên RabbitMQ

Trên tab **Queues and Streams** của RabbitMQ Management (`http://localhost:15672`):
- **`Ready`:** Số thông điệp đang nằm trong hàng đợi, chờ được giao cho consumer (khi tắt worker và gửi bài, `Ready` tăng lên; thông điệp vẫn nằm an toàn nhờ queue `durable: true` và message `Persistent = true`).
- **`Unacked`:** Số thông điệp broker đã giao (`deliver`) cho consumer nhưng **chưa nhận `ACK`** (đang được worker xử lý).
  - Nếu worker xử lý xong và gọi `BasicAckAsync`: broker xóa thông điệp, `Unacked` giảm.
  - Nếu worker sập/tắt trước khi `ACK`: broker phát hiện kết nối đóng, đưa thông điệp quay lại trạng thái `Ready` để giao lại cho worker khác hoặc worker khi bật lại (**at-least-once delivery**).

---

## 5. Ảnh chạy đúng (`CD1`, `CD2`)

| STT | Mô tả | Ảnh minh chứng |
| :--- | :--- | :--- |
| **CD1** | Chạy hệ thống đúng (`Submission.Api`, `Grading.Worker`, `POST /api/submissions` trả `202 Accepted`) | ![CD1](anh/CD1.png) |
| **CD2** | Trang quản trị RabbitMQ (`http://localhost:15672`) tab **Queues and Streams** thấy hàng đợi `edusubmit.grading.jobs` và các cột `Ready`, `Unacked` | ![CD2](anh/CD2.png) |

---

## 6. Bảng Phá thử (khớp với ảnh minh chứng)

| Mã | Thao tác | Dự đoán | Kết quả thật | Giải thích | Ảnh |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **PT1** | `POST /api/submissions` thiếu `answerText` (để trống `""`) khi tạm tắt validation ở API | API vẫn trả `202 Accepted`, đẩy việc vào queue; worker nhận bài lỗi hoặc xử lý giá trị rỗng | Khi tạm comment validation trong `Program.cs`, API trả `202 Accepted` và worker xử lý an toàn bằng cách chấm `score=0` (không treo `Unacked=1`). Đã khôi phục lại validation `400 Bad Request` trong code nộp cuối. | Cần kiểm tra `answerText` ngay tại cửa vào API để từ chối sớm (`400 Bad Request`) và không đẩy dữ liệu không hợp lệ vào hàng đợi. | ![PT1](anh/PT1.png) |
| **PT2** | Tắt RabbitMQ (broker) rồi gọi `POST /api/submissions` | API báo lỗi không kết nối được tới broker | API trả về **`HTTP/1.1 500 Internal Server Error`** kèm lỗi **`RabbitMQ.Client.Exceptions.BrokerUnreachableException: None of the specified endpoints were reachable`**. | Producer (`Submission.Api`) cần kết nối tới broker AMQP (cổng `5672`) để publish thông điệp. | ![PT2](anh/PT2.png) |
| **PT3** | Tắt `Grading.Worker` khi đang nộp bài, sau đó bật lại Worker | Khi worker dừng, bài nộp nằm chờ trong queue (`Ready = 1`). Khi bật lại worker, bài được lấy ra chấm và `Ready` về `0`. | **Trước (PT3a):** Worker dừng, `POST` bài `1006` trả `202 Accepted`, RabbitMQ hiện `Ready = 1`, `Unacked = 0`, `Total = 1`.<br>**Sau (PT3b):** Bật lại worker, worker chấm xong bài `1006` (`score=8`), RabbitMQ về `Ready = 0`, `Unacked = 0`, `Total = 0`. | Nhờ queue `durable: true` và message `Persistent = true`, việc không bị mất khi worker dừng; broker giao lại khi có worker hoạt động (**at-least-once**). | ![PT3a](anh/PT3a.png)<br>![PT3b](anh/PT3b.png) |
| **PT4** | Tắt `Grading.Worker`, nộp liên tiếp 3 bài (`1008`, `1009`, `1010`), sau đó bật lại Worker | Khi tắt worker, hàng đợi tích lũy `Ready = 3`. Khi bật lại worker, worker chấm lần lượt cả 3 bài và `Ready` về `0`. | **Trước (PT4a):** Worker dừng, nộp 3 bài liên tiếp, RabbitMQ hiện `Ready = 3`, `Unacked = 0`, `Total = 3`.<br>**Sau (PT4b):** Bật lại worker, worker chấm xong cả 3 bài (`1008`, `1009`, `1010`), RabbitMQ về `Ready = 0`, `Unacked = 0`, `Total = 0`. | Hàng đợi giúp tách rời thời gian giữa producer và consumer, giữ toàn bộ bài nộp tồn đọng và xử lý dần khi worker khôi phục. | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |

---

## 7. Trả lời ba câu hỏi đầu giờ

1. **Chấm một bài mất 2 giây. Cách đồng bộ (gọi và chờ) và cách hàng đợi: máy khách nhận phản hồi sau bao nhiêu mili giây?**
   - Cách đồng bộ phải chờ trọn thời gian xử lý (khoảng `2.000+ ms`, ví dụ $\approx 2.018\text{ ms}$). Cách dùng hàng đợi trả về **`202 Accepted` sau khoảng $\approx 10\text{ ms}$** (sau khi ghi nhận và đẩy job vào queue). Thời gian chấm thực tế của worker vẫn là $2\text{ giây}$ — hàng đợi không làm hàm chấm chạy nhanh hơn mà dời phần chờ ra khỏi kết nối HTTP.
2. **Dịch vụ chấm bài tắt 10 phút đúng lúc nhiều sinh viên nộp bài trước hạn. Bài nộp đi đâu, có mất không?**
   - Bài nộp vẫn được API tiếp nhận (`202 Accepted`) và nằm chờ trong hàng đợi RabbitMQ (`Ready` tăng). Với queue `durable: true` và message `Persistent = true`, bài không bị mất; khi worker bật lại sẽ lấy các bài tồn đọng ra chấm tiếp.
3. **Chạy nhiều tiến trình chấm bài cùng lúc và gửi nhiều bài. Mỗi bài được chấm mấy lần, ai chấm bài nào?**
   - Mỗi bài được giao cho **đúng một worker** đang rảnh xử lý (competing consumers), các worker chia nhau công việc. Nếu một worker sập trước khi `ACK`, thông điệp quay lại hàng đợi (`Ready`) và được giao lại cho worker khác (cơ chế *at-least-once*).

---

## 8. Bài tập cuối chương: BT1, BT2 và BT4

### BT1 — Priority (`1..3`) và kiểm tra lỗi `400`
- Thêm trường `Priority` (mặc định `1`) vào hợp đồng dữ liệu (`SubmitAssignmentRequest` và `GradingJobMessage`).
- Kiểm tra đầu vào tại API:
  - Thiếu/trống `answerText` (hoặc `studentId`) -> trả `400 Bad Request`, không đẩy vào hàng đợi.
  - `priority` nằm ngoài khoảng `1..3` (ví dụ `priority = 9`) -> trả `400 Bad Request`.
  - `priority` hợp lệ (`1..3`, ví dụ `priority = 3`) -> trả `202 Accepted` và worker in thông tin `priority` khi chấm.

### BT2 — 3 worker cùng chạy và gửi 10 bài (`competing consumers`)
Khi chạy đồng thời 3 tiến trình worker (`W1`, `W2`, `W3`) cùng lắng nghe hàng đợi `edusubmit.grading.jobs` và gửi 10 bài nộp:
- Mỗi bài chỉ được **đúng một worker** nhận và chấm (không bị chấm trùng bởi cả 3 worker).
- Khối lượng được chia đều giữa các worker (ví dụ mẫu phân bổ `3 / 3 / 4` bài; thứ tự và số lượng cụ thể mỗi lần chạy có thể thay đổi tùy thời điểm worker sẵn sàng nhận việc).
- Thêm worker giúp tăng thông lượng xử lý nền mà không cần sửa `Submission.Api`.

| Worker | Bài đã chấm (ví dụ phân bổ) | Số bài | Ghi chú |
| :--- | :--- | :---: | :--- |
| `W1` | `1002`, `1006`, `1009` | 3 | Nhận việc khi rảnh, `ACK` sau khi chấm xong |
| `W2` | `1003`, `1005`, `1008` | 3 | Chia việc cạnh tranh trên cùng hàng đợi |
| `W3` | `1001`, `1004`, `1007`, `1010` | 4 | Không trùng bài với `W1` và `W2` |
| **Tổng** | **10 bài (không trùng)** | **10** | **Mở rộng độc lập, không cần sửa API** |

### BT4 — Nhiều consumer cùng nghe chung một hàng đợi (`Notification.Worker` / worker thứ hai)
- **Kết quả:** Khi nhiều consumer cùng nghe chung **một hàng đợi** (`edusubmit.grading.jobs`), RabbitMQ hoạt động theo cơ chế **competing consumers**: mỗi message chỉ được giao cho **một** consumer xử lý (các consumer **chia nhau** công việc, không phải ai cũng nhận bản sao của mọi message). Nếu một consumer phụ lấy message mà không hoàn tất/cập nhật trạng thái đúng luồng, các bài đó có thể bị giữ ở `Processing` hoặc không được chấm theo kỳ vọng của luồng chính.
- **Đề xuất cách sửa:** Nếu muốn nhiều dịch vụ/bên cùng nhận thông báo khi một sự kiện xảy ra (ví dụ sự kiện chấm xong bài), chuyển từ gửi thẳng 1 queue sang dùng **Exchange kiểu `fanout`**, mỗi bên tiêu thụ (`Grading` / `Notification` / `AuditLog`) có **hàng đợi riêng** bind vào exchange đó để mỗi bên nhận một bản sao sự kiện độc lập.