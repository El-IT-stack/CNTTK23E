# Bài 6 - Hệ thống Hàng đợi Bất đồng bộ với RabbitMQ (.NET 10)

- **Sinh viên:** Bế Thị Thu Uyên
- **MSSV:** DTC245200078
- **Lớp:** CNTTK23E
- **Tên PR:** Bai6 - DTC245200078 - Bế Thị Thu Uyên

---

## Tổng quan cấu trúc bài làm
Thư mục bài làm gồm các thành phần chính:
- **`TaskQueueDemo/`**: Dự án mẫu gửi/nhận message qua hàng đợi RabbitMQ bằng .NET 10 và `RabbitMq.Client` v7.2.2.
- **`AsyncQueueSubmissionSystem/`**: Hệ thống nộp và chấm bài bất đồng bộ **EduSubmit** (`Submission.Api` chạy tại `http://localhost:5000`, `Grading.Worker` tiêu thụ queue `edusubmit.grading.jobs`, kèm `requests.http` kiểm thử).
- **`image/`**: Thư mục lưu ảnh minh chứng các bước thực hiện và kết quả kiểm thử.

---

## 1. Trả lời 3 câu hỏi đầu giờ

### Câu 1: Chờ bao lâu?
- **Xử lý đồng bộ:** Mất khoảng **`2.018 ms`** vì client phải chờ toàn bộ quá trình chấm hoàn tất mới nhận được phản hồi.
- **Dùng hàng đợi (Bài 6):** Trả về **`202 Accepted`** sau khoảng **`≈ 10 ms`**.
- **Lưu ý quan trọng:** Hàng đợi giúp API phản hồi nhanh hơn chứ **không làm việc chấm bài nhanh hơn** — thời gian chấm thực tế vẫn khoảng **2 giây**, chỉ chuyển từ chờ đồng bộ sang xử lý nền ở worker.

### Câu 2: Dịch vụ chấm tắt 10 phút?
- **Bài 5 (đồng bộ / phụ thuộc trực tiếp):** Khi dịch vụ chấm tắt, gọi vào sẽ trả **`503`** và bài không được tiếp nhận.
- **Bài 6 (hàng đợi):** `POST` vẫn trả **`202 Accepted`**, bài nộp nằm chờ trong hàng đợi (`durable` + `persistent`); khi worker bật lại sau 10 phút sẽ lấy ra chấm tiếp mà không mất dữ liệu.

### Câu 3: 3 worker, 10 bài?
- Mỗi bài được giao cho **đúng một worker** xử lý theo mô hình *competing consumers* (ví dụ đo thực tế chia khoảng **`3 / 3 / 4`** bài giữa các worker).
- Nếu một worker bị sập giữa chừng trước khi `ack`, message chưa hoàn tất sẽ được RabbitMQ giao lại cho worker khác (hoặc khi worker khôi phục) để không bị thất lạc.

---

## 2. Vì sao `POST /api/submissions` trả về `202 Accepted`
- Endpoint tiếp nhận chỉ kiểm tra dữ liệu đầu vào (`studentId`, `answerText`, `priority` trong `1..3`), tạo mã bài nộp, đẩy `GradingJobMessage` vào RabbitMQ và trả ngay **`202 Accepted`** kèm đường dẫn theo dõi trạng thái (`statusUrl`).
- Việc chấm bài (`Task.Delay` giả lập chấm điểm) chạy bất đồng bộ trên `Grading.Worker`, giúp API phản hồi nhanh, không bị nghẽn khi nhiều sinh viên nộp cùng lúc và dễ mở rộng số lượng worker.

---

## 3. Luồng xử lý 5 bước
1. **Client** gửi `POST /api/submissions` (kèm thông tin bài nộp và `priority` mặc định `= 1`) đến `Submission.Api` (`http://localhost:5000`).
2. **`Submission.Api`** kiểm tra đầu vào (trả `400 Bad Request` nếu thiếu dữ liệu bắt buộc hoặc `priority` ngoài `1..3`), lưu trạng thái ban đầu và publish message bền vững (`Persistent = true`) vào queue `edusubmit.grading.jobs`.
3. **RabbitMQ** giữ message trong queue `edusubmit.grading.jobs` ở trạng thái **`Ready`** cho đến khi có consumer nhận.
4. **`Grading.Worker`** nhận message (`autoAck: false`, chuyển sang **`Unacked`**), thực hiện chấm điểm và ghi log kèm `priority`.
5. **Worker** gọi `BasicAckAsync` sau khi chấm xong để RabbitMQ xóa message khỏi queue (nếu worker chết trước khi `ack`, message được giao lại).

---

## 4. Ý nghĩa `Ready` và `Unacked` trên RabbitMQ
- **`Ready`**: Số lượng message đang nằm chờ trong queue, chưa được consumer nào nhận xử lý.
- **`Unacked`**: Số lượng message đã được RabbitMQ giao cho consumer nhưng chưa nhận được xác nhận hoàn tất (`ack`). Nếu worker tắt đột ngột trước khi gọi `ack`, RabbitMQ phát hiện kết nối đóng và đưa message `Unacked` trở lại **`Ready`** để giao lại.

---

## 5. BT1, BT2 và BT4

### BT1 — Priority (1..3) và kiểm tra 400
- `SubmitAssignmentRequest` và `GradingJobMessage` bổ sung trường `Priority` (mặc định `1`, hợp lệ từ `1` đến `3`).
- `Submission.Api` kiểm tra `Priority` nằm trong khoảng `1..3` (và kiểm tra `answerText`), trả **`400 Bad Request`** nếu không hợp lệ, trả **`202 Accepted`** nếu hợp lệ; `Grading.Worker` in log kèm `priority=...`.

### BT2 — Chia tải với 3 `Grading.Worker` (10 bài)
Khi chạy đồng thời 3 instance `Grading.Worker` cùng lắng nghe queue `edusubmit.grading.jobs` và gửi 10 bài, RabbitMQ phân phối message theo cơ chế chia tải giữa các worker (`autoAck: false`):

| Worker | Số bài chấm được | Ghi chú / Giải thích |
| :--- | :---: | :--- |
| **W1** | *(điền số thật của W1)* | Nhận theo lượt từ queue chung `edusubmit.grading.jobs` |
| **W2** | *(điền số thật của W2)* | Xử lý song song độc lập với W1 và W3 |
| **W3** | *(điền số thật của W3)* | Xử lý song song độc lập với W1 và W2 |

### BT4 — `Notification.Worker` nghe chung queue & Đề xuất `fanout`
- **Nếu `Notification.Worker` nghe chung queue `edusubmit.grading.jobs`:** Các worker sẽ **chia nhau** nhận từng message (mỗi message chỉ giao cho 1 consumer), nên `Notification.Worker` sẽ lấy bớt job chứ không phải cả hai cùng nhận toàn bộ bài nộp.
- **Đề xuất sửa bằng `fanout` exchange:** Khai báo một exchange kiểu `fanout` (ví dụ `edusubmit.submissions.fanout`), bind queue của `Grading.Worker` và queue riêng của `Notification.Worker` vào exchange này. Khi có bài nộp mới, API publish vào `fanout` exchange để mọi queue gắn vào đều nhận được bản sao message riêng biệt.

---

## 6. Phá thử

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| :--- | :--- | :--- | :--- |
| **POST thiếu `answerText`** | API trả `400` (hoặc nếu chưa chặn sớm thì lọt vào worker lỗi) | Trả `400` khi đã bật validate đầu vào (trước đó: `202`; worker lỗi, `Unacked` 1 kẹt mãi) | Validate đầu vào chặn sớm ở API; lỗi trước `ack` khiến message chưa hoàn tất nên kẹt `Unacked` |
| **POST JSON hỏng `{ abc`** | API từ chối request và không đẩy vào queue | Trả `400`, không vào hàng đợi | Minimal API từ chối khi đọc/deserialize body JSON không hợp lệ |
| **Tắt RabbitMQ rồi POST** | API lỗi vì mất kết nối tới broker | Lỗi phía server (`500` / `BrokerUnreachableException`) | Publisher phụ thuộc kết nối broker khi publish message |
| **`docker pause` RabbitMQ rồi POST** | Request bị treo / chờ lâu | Treo, hết giờ chờ sau khoảng 40 giây | Không cấu hình thời hạn timeout ngắn khi chờ broker |
| **`Notification.Worker` nghe chung queue** | Hai worker chia nhau message trên cùng queue | Lấy mất 3/4 bài, 3 bài kẹt `Processing` | Một queue chia tải (competing consumers), không broadcast tới mọi worker |
| **Đổi `GradingQueue` ở worker** | Worker không nhận job từ queue cũ | Worker chờ mãi; xuất hiện 2 queue trên Management UI (`15672`) | Khai báo tên queue khác sẽ tạo thêm queue mới thay vì đọc queue cũ |
