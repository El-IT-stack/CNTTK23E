# AsyncQueueSubmissionSystem (EduSubmit) — Bài 6: Chấm bài nền với RabbitMQ

## 1. Giải thích
1. **Vì sao API trả về `202 Accepted` thay vì `200 OK`?**
   - Việc chấm bài mất nhiều thời gian (2 giây đến 2 phút). Nếu giữ kết nối HTTP chờ chấm xong mới trả `200 OK`, người dùng phải chờ lâu và dễ timeout khi tải cao.
   - Trả về `202 Accepted` kèm `status: "Processing"` và `statusUrl` nghĩa là: **API đã tiếp nhận bài nộp và xếp vào hàng đợi thành công**, việc chấm bài được chuyển sang tiến trình nền (`Grading.Worker`).

2. **Luồng xử lý 5 bước:**
   - **Bước 1:** Sinh viên gửi `POST /api/submissions` tới `Submission.Api` (cổng `5000`).
   - **Bước 2:** `Submission.Api` kiểm tra đầu vào, cấp `submissionId`, lưu trạng thái `"Processing"` vào `SubmissionStore`.
   - **Bước 3:** `Submission.Api` đóng gói `GradingJobMessage` (JSON) gửi vào hàng đợi `edusubmit.grading.jobs` trên RabbitMQ (`BasicPublishAsync`), rồi trả ngay `202 Accepted` (~10 ms).
   - **Bước 4:** RabbitMQ giữ thông điệp bền vững và đẩy (`deliver`) cho một `Grading.Worker` đang rảnh.
   - **Bước 5:** `Grading.Worker` chấm bài (delay 2 giây), in kết quả `"Da cham submission ..."` rồi mới gửi `BasicAckAsync` để broker xóa thông điệp.

3. **Ý nghĩa `Ready` / `Unacked` & BT4 (`Notification.Worker` nghe cùng hàng đợi):**
   - `Ready`: số thông điệp đang nằm chờ trong hàng đợi để giao cho worker. `Unacked`: số thông điệp đã giao cho worker nhưng chưa nhận `BasicAckAsync`. Nếu worker tắt giữa chừng trước khi `ack`, thông điệp tự quay lại `Ready` và được worker khác nhận với cờ `GIAO LAI`.
   - **BT4:** Nếu `Notification.Worker` nghe **cùng** hàng đợi `edusubmit.grading.jobs` với `Grading.Worker`, hai bên sẽ **chia nhau** thông điệp (mỗi bài chỉ 1 bên nhận, bài rơi vào `Notification.Worker` sẽ không được chấm và kẹt `"Processing"` mãi). Cách sửa: dùng **Fanout Exchange** (Bài 7) để mỗi dịch vụ có một hàng đợi riêng nhận bản sao sự kiện `SubmissionGraded`.

## 2. Minh chứng chạy được (CD1, CD2)
- **CD1:** Chạy `TaskQueueDemo` gửi/nhận thông điệp thành công:
  ![CD1](../anh/CD1.png)
- **CD2:** Chạy `Submission.Api` (trả `202`) và `Grading.Worker` (chấm bài + `BT1` priority/400):
  ![CD2](../anh/CD2.png)

## 3. BT2: Chạy 3 `Grading.Worker` cùng lúc với 10 bài
| Worker | Bài đã chấm | Số bài |
| :--- | :--- | :--- |
| **W1** | 1002, 1006, 1009 | 3 |
| **W2** | 1003, 1005, 1008 | 3 |
| **W3** | 1001, 1004, 1007, 1010 | 4 |
| **Tổng** | **Không bài nào trùng** | **10** |

## 4. Phá thử (có ảnh minh chứng)
| Mã | Thao tác | Dự đoán | Kết quả thật | Giải thích | Ảnh minh chứng |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **PT1** | `POST` thiếu `answerText` | `400 Bad Request` | `400 Bad Request` (`"studentId va answerText la bat buoc."`) | Kiểm tra đầu vào ở `Submission.Api` trước khi đẩy vào queue | ![PT1](../anh/PT1.png) |
| **PT2** | `POST` với `priority=9` (ngoài `1..3`) | `400 Bad Request` | `400 Bad Request` (`"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."`) | Validation chặn giá trị `priority` không hợp lệ ở API | ![PT2](../anh/PT2.png) |
| **PT3a** | `docker stop bulk_notification_rabbitmq` | Container chuyển sang `Exited` | `Exited (0)` | Broker bị dừng chủ động trước khi test lỗi kết nối | ![PT3a](../anh/PT3a.png) |
| **PT3b** | `POST /api/submissions` khi broker đang tắt | API lỗi không gửi được | `500 Internal Server Error` (`BrokerUnreachableException`) | Không kết nối được `127.0.0.1:5672` để publish job | ![PT3b](../anh/PT3b.png) |
| **PT4a** | `docker start` broker & gọi lại `POST` ngay | Broker lên lại, kiểm tra phản hồi | `Up 3 seconds`, `POST` vẫn `500 Internal Server Error` | Broker vừa khởi động lại / kết nối cũ chưa sẵn sàng | ![PT4a](../anh/PT4a.png) |
| **PT4b** | Kiểm tra lại sau khi broker ổn định | Hệ thống phục hồi bình thường | `Up 2 minutes`, `POST` trả `202 Accepted` (`submissionId: 11`, `status: "Processing"`) | Kết nối hoạt động lại, bài nộp được tiếp nhận | ![PT4b](../anh/PT4b.png) |
