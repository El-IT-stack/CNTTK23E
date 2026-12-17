# Bài 6: Xử lý bất đồng bộ với hàng đợi RabbitMQ và Worker Service

- **Họ và tên:** Bế Thị Thu Uyên
- **MSSV:** DTC245200078
- **Lớp:** CNTTK23E
- **Môn học:** Phát triển ứng dụng phân tán — ICTU
- **Tên PR:** Bai6 - DTC245200078 - Bế Thị Thu Uyên
- **Thư mục bài làm:** `Bai 6/` (`TaskQueueDemo/`, `AsyncQueueSubmissionSystem/`, `image/`, `README.md`)

---

## Tổng quan quá trình thực hiện & cấu trúc bài làm

Thư mục bài làm gồm hai dự án .NET 10 chạy trên RabbitMQ (`RabbitMq.Client` v7.2.2) và thư mục minh chứng:
- **`TaskQueueDemo/`**: Đã thiết lập môi trường, cấu hình và chạy gửi/nhận thông điệp qua hàng đợi RabbitMQ (`src/`, `.gitignore`, `TaskQueueDemo.slnx`).
- **`AsyncQueueSubmissionSystem/`**: Đã kiểm thử API/Worker qua `requests.http` và log thực tế, xử lý xung đột khóa file/tiến trình (PID) khi chạy lại và hoàn thiện **BT1** (kiểm tra phạm vi ưu tiên `1..3` trả `400` khi sai và `202` khi hợp lệ, worker in log priority). *(Không làm BT2 và BT4).*
- **`image/`**: Lưu ảnh chụp màn hình quá trình thực hiện, kiểm thử API/Worker, xử lý tiến trình và đối chiếu kết quả.

---

## 1. Vì sao `POST /api/submissions` trả về `202 Accepted` thay vì `200 OK`?

Trong xử lý đồng bộ, request nộp bài phải giữ kết nối HTTP chờ đến khi chấm xong mới trả kết quả (`200 OK`). Cách này dễ gặp 3 vấn đề:
1. **Phụ thuộc trực tiếp theo thời gian:** Dịch vụ chấm tắt hoặc chậm lúc cao điểm sẽ làm request chờ lâu hoặc lỗi ngay.
2. **Không chịu được tải đột biến:** Khi nhiều sinh viên nộp dồn dập, chấm trực tiếp dễ làm nghẽn luồng chính.
3. **Giữ kết nối mở lâu:** Chấm bài mất thời gian (khoảng 2 giây hoặc lâu hơn) khiến kết nối dễ timeout hoặc rớt giữa chừng.

Ở **Bài 6**, `Submission.Api` kiểm tra dữ liệu đầu vào (`studentId`, `answerText`, `priority` trong `1..3`), cấp mã `submissionId` với trạng thái ban đầu `"Processing"`, đóng gói `GradingJobMessage` (JSON) gửi vào hàng đợi bền vững `edusubmit.grading.jobs` trên RabbitMQ và trả về ngay **`202 Accepted`** kèm đường dẫn theo dõi trạng thái (`statusUrl`) sau khoảng $\approx 10\text{ ms}$.

Mã `202 Accepted` nghĩa là **hệ thống đã nhận bài và đưa vào hàng đợi xử lý nền**, chưa có điểm ngay; client dùng `statusUrl` để hỏi lại trạng thái sau.

---

## 2. Luồng xử lý 5 bước của hệ thống (`AsyncQueueSubmissionSystem`)

```text
[1. Client POST] ──► [2. Submission.Api] ──► [3. RabbitMQ Queue] ──► [4. Grading.Worker] ──► [5. Client GET statusUrl]
```

1. **Client gửi bài (`POST /api/submissions`):** Gửi `SubmitAssignmentRequest` (`assignmentId`, `studentId`, `answerText`, `priority` mặc định `1`) tới `Submission.Api` (`http://localhost:5000`).
2. **API tiếp nhận & trả `202`:** `Submission.Api` kiểm tra dữ liệu đầu vào (trả `400 Bad Request` nếu thiếu dữ liệu hoặc `priority` ngoài `1..3`), tạo `submissionId` (trạng thái `"Processing"`), tạo `GradingJobMessage` và trả ngay `202 Accepted` + `statusUrl`.
3. **Đẩy thông điệp vào hàng đợi:** Publisher khai báo queue `edusubmit.grading.jobs` (`durable: true`) và publish payload JSON (`Persistent = true`) vào RabbitMQ.
4. **Worker chấm bài nền (`Grading.Worker`):** Lắng nghe queue với `autoAck: false`, đọc message, giả lập chấm bài ($\approx 2\text{ s}$), in log kết quả kèm `priority` rồi mới gọi `BasicAckAsync` để broker xóa thông điệp.
5. **Client hỏi lại trạng thái (`GET /api/submissions/{id}`):** Kiểm tra trạng thái hiện tại qua `statusUrl` (trả `200 OK` nếu tồn tại, `404 Not Found` nếu không tồn tại).

---

## 3. Lệnh chạy hệ thống

### Khởi chạy RabbitMQ bằng Docker
```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```
Trang quản trị RabbitMQ: `http://localhost:15672` (tài khoản mặc định `guest` / `guest`).

### Chạy `TaskQueueDemo` (.NET 10, `RabbitMq.Client` v7.2.2)
```powershell
cd "D:\Code_Demo\Bai 6\TaskQueueDemo"
dotnet build TaskQueueDemo.slnx
dotnet run --project src/MessageSender
dotnet run --project src/TaskProcessor
```

### Chạy `AsyncQueueSubmissionSystem` (.NET 10, `RabbitMq.Client` v7.2.2)
```powershell
cd "D:\Code_Demo\Bai 6\AsyncQueueSubmissionSystem"
dotnet build AsyncQueueSubmissionSystem.slnx
dotnet run --project src/Submission.Api --urls http://localhost:5000
dotnet run --project src/Grading.Worker
```

---

## 4. Ý nghĩa trạng thái `Ready` và `Unacked` trên RabbitMQ

Trên tab **Queues** của RabbitMQ Management (`http://localhost:15672`):
- **`Ready`:** Số thông điệp đang nằm chờ trong hàng đợi, chờ được giao cho consumer (khi tắt worker và gửi bài, `Ready` tăng lên; thông điệp vẫn nằm an toàn nhờ queue `durable: true` và message `Persistent = true`).
- **`Unacked`:** Số thông điệp broker đã giao cho consumer nhưng **chưa nhận `ACK`** (đang được worker xử lý).
  - Nếu worker xử lý xong và gọi `BasicAckAsync`: broker xóa thông điệp, `Unacked` giảm.
  - Nếu worker sập/tắt trước khi gọi `ACK`: broker phát hiện kết nối đóng, đưa thông điệp quay lại trạng thái `Ready` để giao lại cho worker khác hoặc worker khi bật lại (**at-least-once delivery**).

---

## 5. Phần bài làm: BT1 — Priority (`1..3`) và kiểm tra lỗi `400`

- Thêm trường `Priority` (mặc định `1`) vào `SubmitAssignmentRequest` và `GradingJobMessage`.
- Kiểm tra đầu vào tại `Submission.Api`:
  - Thiếu/trống `answerText` -> trả `400 Bad Request`, không đẩy vào hàng đợi.
  - `priority` nằm ngoài khoảng `1..3` (ví dụ `priority = 9`) -> trả `400 Bad Request`.
  - `priority` hợp lệ (`1..3`, ví dụ `1`, `2`, `3`) -> trả `202 Accepted` và `Grading.Worker` in log kèm `priority=...`.
- Đã kiểm chứng qua `requests.http`, chạy lại `Submission.Api` trên cổng `:5000` sau khi giải phóng tiến trình/khóa file (PID) và đối chiếu log worker.

---

## 6. Bảng Phá thử

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| :--- | :--- | :--- | :--- |
| `POST /api/submissions` thiếu `answerText` | API trả `400 Bad Request` (hoặc lỗi nếu chưa chặn sớm) | Trả `400 Bad Request` khi đã bật validate đầu vào (trước đó: `202`; worker lỗi, `Unacked` 1 kẹt mãi) | Cần kiểm tra đầu vào chặt ở API; lỗi xảy ra trước khi gọi `ack` khiến message chưa hoàn tất |
| `POST /api/submissions` gửi JSON hỏng `{ abc` | API từ chối request, không đẩy vào queue | Trả `400 Bad Request`, không vào hàng đợi | Minimal API từ chối khi đọc/deserialize body JSON không hợp lệ |
| Tắt RabbitMQ rồi gọi `POST /api/submissions` | API báo lỗi không kết nối được tới broker | Lỗi phía server (`500` / `BrokerUnreachableException`) | Publisher phụ thuộc kết nối tới RabbitMQ broker khi gửi message |
| `docker pause` RabbitMQ rồi gọi `POST` | Request bị treo / chờ lâu | Treo, hết giờ chờ sau khoảng 40 giây | Không cấu hình thời hạn chờ (`timeout`) khi gửi |
| Đổi `GradingQueue` ở worker | Worker không nhận job từ queue cũ | Worker chờ mãi; xuất hiện 2 hàng đợi trên giao diện `15672` | Khai báo tên queue khác sẽ tạo thêm queue mới thay vì đọc queue cũ |

---

## 7. Trả lời ba câu hỏi đầu giờ

1. **Chấm một bài mất 2 giây. Cách đồng bộ (gọi và chờ) và cách hàng đợi: máy khách nhận phản hồi sau bao nhiêu mili giây?**
   - Cách đồng bộ mất khoảng **`2.018 ms`** vì phải chờ chấm xong. Cách dùng hàng đợi trả về **`202 Accepted` sau khoảng `≈ 10 ms`**. Thời gian chấm thực tế vẫn khoảng **2 giây** — hàng đợi không làm việc chấm bài nhanh hơn mà chuyển xử lý sang worker nền.
2. **Dịch vụ chấm bài tắt 10 phút đúng lúc nhiều sinh viên nộp bài trước hạn. Bài nộp đi đâu, có mất không?**
   - Bài 5 trả `503` và không nhận được bài khi dịch vụ chấm tắt. Bài 6 vẫn trả `202 Accepted`, bài nộp nằm chờ trong hàng đợi (`durable` + `persistent`) và không bị mất; khi worker bật lại sau 10 phút sẽ lấy ra chấm tiếp.
3. **Chạy nhiều tiến trình chấm bài cùng lúc và gửi nhiều bài. Mỗi bài được chấm mấy lần, ai chấm bài nào?**
   - Mỗi bài được giao cho **đúng một worker** xử lý theo mô hình *competing consumers* (ví dụ đo thực tế chia khoảng `3 / 3 / 4`). Nếu một worker sập giữa chừng trước khi `ack`, message chưa hoàn tất sẽ được giao lại để không bị mất.

---

## 8. Ảnh kết quả minh chứng (thư mục `image/`)

- `image/01-api-running-and-requests-http.png` — `Submission.Api` chạy tại `:5000` và `requests.http` kiểm thử `priority` / `400`
- `image/02-worker-restarted-after-kill-pid.png` — Khởi động lại `Grading.Worker` sau khi giải phóng tiến trình khóa file `.exe`
- `image/03-bt1-202-and-400-responses.png` — Kết quả `202 Accepted` cho priority hợp lệ (`1..3`) và `400 Bad Request` cho priority `9`
- `image/04-worker-priority-log.png` — `Grading.Worker` in log chấm bài kèm `priority`
- `image/05-rabbitmq-ready-unacked.png` — Trạng thái `Ready` và `Unacked` trên RabbitMQ Management (`localhost:15672`)