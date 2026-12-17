# AsyncQueueSubmissionSystem (EduSubmit) — Phần 3: Chấm bài nền với RabbitMQ

## 1. Vì sao API trả về `202 Accepted` thay vì `200 OK`?
- Việc chấm bài mất nhiều thời gian (2 giây đến 2 phút). Nếu giữ kết nối HTTP chờ chấm xong mới trả `200 OK`, người dùng phải chờ lâu, dễ gặp timeout khi tải cao.
- Trả về `202 Accepted` kèm `status: "Processing"` và `statusUrl` nghĩa là: **API đã tiếp nhận bài nộp và xếp vào hàng đợi thành công**, việc chấm bài được chuyển sang tiến trình nền (`Grading.Worker`).

## 2. Luồng xử lý 5 bước
1. **Sinh viên (Client)** gửi `POST /api/submissions` tới `Submission.Api` (cổng `5000`).
2. **`Submission.Api`** kiểm tra đầu vào, cấp `submissionId`, lưu trạng thái `"Processing"` vào `SubmissionStore`.
3. **`Submission.Api`** đóng gói `GradingJobMessage` (JSON) gửi vào hàng đợi `edusubmit.grading.jobs` trên RabbitMQ (`BasicPublishAsync`), rồi trả ngay `202 Accepted` (~10 ms).
4. **RabbitMQ** giữ thông điệp bền vững và đẩy (`deliver`) cho một `Grading.Worker` đang rảnh.
5. **`Grading.Worker`** chấm bài (delay 2 giây), in kết quả `"Da cham submission ..."` rồi mới gửi `BasicAckAsync` để broker xóa thông điệp.

## 3. Minh chứng chạy thực tế & BT3 (Ready / Unacked)
- Khi tắt worker và nộp bài, thông điệp nằm chờ trong hàng đợi (`Ready`), bật lại worker sẽ chấm tiếp không mất bài; tắt worker giữa chừng trước khi `ack`, thông điệp quay lại `Ready` và được worker khác nhận với cờ `GIAO LAI`:
  - ![Minh chứng 1](imager/image.png)
  - ![Minh chứng 2](imager/image1.png)
  - ![Minh chứng 3](imager/image2.png)
  - ![Minh chứng 4](imager/image3.png)
  - ![Minh chứng 5](imager/image4.png)
  - ![Minh chứng 6](imager/image5.png)

## 4. BT2: Chạy 3 `Grading.Worker` cùng lúc với 10 bài
| Worker | Bài đã chấm | Số bài |
| :--- | :--- | :--- |
| **W1** | 1002, 1006, 1009 | 3 |
| **W2** | 1003, 1005, 1008 | 3 |
| **W3** | 1001, 1004, 1007, 1010 | 4 |
| **Tổng** | **Không bài nào trùng** | **10** |

*Giải thích:* Các worker cùng lắng nghe một hàng đợi `edusubmit.grading.jobs` theo mô hình **Competing Consumers** (bên tiêu thụ cạnh tranh). Mỗi thông điệp chỉ được giao cho **đúng một** worker xử lý, giúp chia đều tải và mở rộng độc lập mà không cần sửa API.

## 5. BT4: `Notification.Worker` nghe cùng hàng đợi & đề xuất sửa
- **Hiện tượng:** Khi `Notification.Worker` nghe **cùng** hàng đợi `edusubmit.grading.jobs` với `Grading.Worker`, hai bên không cùng nhận được một bài mà **chia nhau** thông điệp (ví dụ `Notification.Worker` lấy mất 3/4 bài khiến 3 bài đó không được chấm và kẹt ở trạng thái `"Processing"` mãi mãi).
- **Đề xuất cách sửa:** Dùng **Fanout Exchange** (học ở Bài 7). Khi chấm xong, `Grading.Worker` phát sự kiện `SubmissionGraded` vào `fanout exchange`; mỗi dịch vụ (`Notification`, `Audit log`, ...) có **một hàng đợi riêng** nối với exchange đó để mọi bên đều nhận được bản sao thông điệp.

## 6. Phá thử
| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| :--- | :--- | :--- | :--- |
| `POST` thiếu `answerText` | API từ chối `400 Bad Request` | `400 Bad Request` (`studentId va answerText la bat buoc.`) | Đã kiểm tra đầu vào ở `Submission.Api` trước khi đưa vào hàng đợi |
| `POST` JSON hỏng `{ abc` | API từ chối `400` | `400 Bad Request`, không vào hàng đợi | Minimal API tự động từ chối khi không parse được JSON body |
| Tắt RabbitMQ rồi `POST` | API lỗi không gửi được | `500 BrokerUnreachableException` | API phụ thuộc vào broker để đẩy việc vào hàng đợi |
| Đổi tên `GradingQueue` ở worker | Worker không nhận được bài | Worker chờ mãi; trên trang 15672 xuất hiện 2 hàng đợi | Gõ khác tên queue khiến worker tạo và nghe một hàng đợi mới |
