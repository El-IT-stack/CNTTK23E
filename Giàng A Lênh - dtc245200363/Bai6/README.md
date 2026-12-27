# Bài 6: Xử lý bất đồng bộ với hàng đợi và Worker Service

- **Sinh viên:** Giàng A Lênh
- **MSSV:** DTC245200363
- **PR:** `Bai6-DTC245200363-Giàng A Lênh`

## Cấu trúc thư mục

- `TaskQueueDemo/`: Solution demo cơ bản (`Messaging.Contracts`, `MessageSender`, `TaskProcessor`).
- `AsyncQueueSubmissionSystem/`: Solution EduSubmit (`EduSubmit.Contracts`, `Submission.Api`, `Grading.Worker`).
- `requests.http`: 8+ ca kiểm thử HTTP (bao gồm BT1 và các ca phá thử).
- `anh/`: Thư mục chứa ảnh minh chứng (`CD1`, `CD2`, `PT1`, `PT2`, `PT3a`, `PT3b`, `PT4a`, `PT4b`).

---

## Phần 1: Giải thích

### 1. Vì sao API trả `202 Accepted` thay vì `200 OK`? Việc chấm bài có nhanh hơn không?
- `202 Accepted` có nghĩa là API đã tiếp nhận yêu cầu và đưa việc vào hàng đợi `edusubmit.grading.jobs`, nhưng **chưa chấm xong** (trạng thái `"Processing"`, kèm `statusUrl` để hỏi lại sau).
- Việc chấm bài **không nhanh hơn** (vẫn mất ~2 giây/bài). Hàng đợi chỉ **tách rời thời gian** (temporal decoupling): chuyển thời gian chờ từ kết nối HTTP của người dùng sang tiến trình nền (`Grading.Worker`), giúp API phản hồi ngay sau ~10 ms.

### 2. Luồng 5 bước và ý nghĩa `Ready` / `Unacked`
1. **Bước 1:** Máy khách gửi `POST /api/submissions` tới `Submission.Api` (`:5000`).
2. **Bước 2:** `Submission.Api` cấp `submissionId`, trả ngay `202 Accepted` + `statusUrl`.
3. **Bước 3:** `Submission.Api` đóng gói `GradingJobMessage` (JSON) và `BasicPublishAsync` vào hàng đợi `edusubmit.grading.jobs` trên RabbitMQ (`:5672`).
4. **Bước 4:** RabbitMQ đẩy thông điệp cho một `Grading.Worker` đang rảnh (`BasicConsumeAsync`, `autoAck: false`).
5. **Bước 5:** `Grading.Worker` chấm bài (2 giây), xong mới gọi `BasicAckAsync` để RabbitMQ xóa thông điệp.

- **`Ready`**: Số thông điệp đang nằm chờ trong hàng đợi chưa có worker nào nhận (ví dụ: khi tắt hết worker rồi nộp 3 bài thì `Ready = 3, Unacked = 0`).
- **`Unacked`**: Số thông điệp đã giao cho worker nhưng worker chưa xác nhận (`BasicAckAsync`). Nếu worker sập giữa chừng trước khi ACK, RabbitMQ tự động đưa thông điệp từ `Unacked` về lại `Ready` để giao cho worker khác (`GIAO LAI`).

### 3. Bảng kết quả BT2 (3 worker, 10 bài) & Trả lời BT4
**BT2 – Competing Consumers (3 worker chạy song song, `prefetchCount = 1`):**

| Worker | Các bài đã chấm | Số bài |
|---|---|---|
| W1 | 1002, 1006, 1009 | 3 |
| W2 | 1003, 1005, 1008 | 3 |
| W3 | 1001, 1004, 1007, 1010 | 4 |
| **Tổng** | **Không bài nào trùng** | **10** |

**BT4 – `Notification.Worker` nghe cùng hàng đợi `edusubmit.grading.jobs`:**
- **Hiện tượng:** Hai bên **chia nhau** thông điệp (mỗi bài chỉ đi tới **một** trong hai worker), dẫn đến các bài mà `Notification.Worker` lấy mất sẽ không được `Grading.Worker` chấm.
- **Đề xuất cách sửa:** Dùng **Fanout Exchange** (Bài 7): `Grading.Worker` chấm xong phát sự kiện `SubmissionGraded` vào `fanout` exchange; mỗi dịch vụ (`Notification.Worker`, `AuditLog.Worker`) có một **queue riêng** bind vào exchange đó để mọi bên đều nhận được bản sao.

---

## Phần 2: Ảnh chạy đạt (CD1, CD2)

| Mã | Mô tả | Ảnh minh chứng |
|---|---|---|
| CD1 | `TaskQueueDemo`: `MessageSender` gửi việc & `TaskProcessor` nhận/ack | ![CD1](anh/CD1.png) |
| CD2 | `AsyncQueueSubmissionSystem`: API trả 202 & `Grading.Worker` in `Da cham` | ![CD2](anh/CD2.png) |

---

## Phần 3: Bảng phá thử

| Mã | Thao tác | Dự đoán | Kết quả thật | Giải thích | Ảnh minh chứng |
|---|---|---|---|---|---|
| **PT1** | `POST /api/submissions` thiếu `answerText` | API từ chối 400 hoặc đẩy bài rỗng vào queue | API trả `400 Bad Request` (`studentId va answerText la bat buoc.`), không vào queue | Đã kiểm tra đầu vào ở API trước khi publish (BT1) | ![PT1](anh/PT1.png) |
| **PT2** | `POST /api/submissions` với JSON hỏng `{ abc` | Minimal API báo lỗi 400 | `400 Bad Request`, không có thông điệp vào hàng đợi | Minimal API từ chối ngay khi parse JSON body | ![PT2](anh/PT2.png) |
| **PT3a** | Tắt `Grading.Worker`, nộp 3 bài qua API | API vẫn trả 202, bài nằm chờ trong queue | API trả `202 Accepted` cho cả 3 bài; RabbitMQ hiện `Ready = 3, Unacked = 0` | Tách rời thời gian: hàng đợi giữ việc khi worker tắt | ![PT3a](anh/PT3a.png) |
| **PT3b** | Bật lại `Grading.Worker` sau PT3a | Worker tự lấy 3 bài tồn để chấm | `Grading.Worker` in `Da cham` đủ 3 bài, queue về `Ready = 0, Unacked = 0` | Hàng đợi `durable` giữ việc, worker bật lại sẽ nhận | ![PT3b](anh/PT3b.png) |
| **PT4a** | Tắt `Grading.Worker` giữa chừng khi đang chấm (chưa ACK) | Thông điệp quay lại hàng đợi | `Unacked = 1` chuyển về `Ready = 1` ngay khi worker ngắt kết nối | Nhờ `autoAck: false`, broker chỉ xóa khi nhận ACK | ![PT4a](anh/PT4a.png) |
| **PT4b** | Bật worker khác sau PT4a | Worker mới nhận lại bài đó | Worker mới nhận bài kèm cờ `GIAO LAI` (`Redelivered = true`) và chấm xong | Đảm bảo xử lý ít nhất một lần (at-least-once) | ![PT4b](anh/PT4b.png) |
