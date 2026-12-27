# Bài 6: Xử lý bất đồng bộ với hàng đợi và Worker Service

- **Họ tên:** Lý A Vinh
- **MSSV:** DTC245200194
- **Tiêu đề PR:** `Bai6 - DTC245200194 - Lý A Vinh`

## 1. Ảnh chạy được (`CD1`, `CD2`)

| Nội dung | Ảnh minh chứng |
| --- | --- |
| **CD1:** `TaskQueueDemo` (`MessageSender` gửi việc + `TaskProcessor` nhận/xử lý) | ![CD1](anh/CD1.png) |
| **CD2:** `AsyncQueueSubmissionSystem` (`Submission.Api` trả 202 + `Grading.Worker` chấm bài) | ![CD2](anh/CD2.png) |

## 2. Giải thích (3 câu trọng tâm)

### Câu 1: Vì sao `POST /api/submissions` trả `202 Accepted` chứ không trả `200 OK`?
- Chấm bài là tác vụ mất nhiều thời gian (giả lập 2 giây, thực tế có thể vài phút). Nếu dùng `200 OK` đồng bộ, kết nối HTTP phải giữ mở suốt quá trình chấm, dễ gây timeout và nghẽn luồng chính khi nhiều sinh viên nộp cùng lúc.
- Trả `202 Accepted` kèm `statusUrl` nghĩa là API đã tiếp nhận bài, đóng gói `GradingJobMessage` đưa vào hàng đợi RabbitMQ và hẹn người dùng hỏi lại sau.

### Câu 2: Luồng 5 bước trong `AsyncQueueSubmissionSystem`
1. **Sinh viên (Client)** gửi `POST /api/submissions` tới `Submission.Api` (cổng 5000).
2. **`Submission.Api`** kiểm tra đầu vào, cấp `submissionId`, lưu trạng thái `Processing` và trả ngay `202 Accepted` (~10 ms).
3. **`Submission.Api` (Producer)** tuần tự hóa `GradingJobMessage` sang JSON/byte và publish vào hàng đợi `edusubmit.grading.jobs` trên RabbitMQ.
4. **RabbitMQ** giữ thông điệp bền vững trên đĩa và đẩy tới một `Grading.Worker` (Consumer) đang rảnh (`prefetchCount: 1`).
5. **`Grading.Worker`** chấm bài (2 giây), in kết quả và gửi `BasicAckAsync` để RabbitMQ xóa thông điệp khỏi hàng đợi.

### Câu 3: Ý nghĩa `Ready` và `Unacked` trên trang quản trị RabbitMQ (15672)
- **`Ready`:** số thông điệp đang nằm chờ trong hàng đợi, chưa có worker nào nhận (ví dụ khi tắt worker rồi nộp 3 bài thì `Ready = 3`).
- **`Unacked`:** số thông điệp đã được giao cho worker xử lý nhưng worker chưa gửi `ACK` xác nhận xong. Nếu worker sập trước khi `ACK`, thông điệp tự động quay lại trạng thái `Ready` để worker khác nhận.

## 3. Bảng kết quả BT2 (3 worker, 10 bài)

| Worker | Bài đã chấm | Số bài |
| --- | --- | --- |
| `W1` | *(điền sau khi chạy thực tế)* | |
| `W2` | *(điền sau khi chạy thực tế)* | |
| `W3` | *(điền sau khi chạy thực tế)* | |
| **Tổng** | Không bài nào trùng (competing consumers) | **10** |

## 4. Trả lời BT4 (`Notification.Worker` nghe cùng hàng đợi)
- **Hiện tượng:** Hai bên **không** cùng nhận một thông điệp; RabbitMQ chia đều thông điệp theo cơ chế *competing consumers* nên `Notification.Worker` lấy mất một phần bài, khiến các bài đó kẹt ở trạng thái `Processing` mãi mãi.
- **Đề xuất cách sửa:** Dùng **Fanout Exchange** (hoặc Topic Exchange) ở Bài 7: mỗi dịch vụ (`Grading.Worker`, `Notification.Worker`, `AuditLog`) có một hàng đợi riêng bind vào cùng exchange để mọi bên đều nhận bản sao sự kiện.

## 5. Bảng phá thử (có ảnh minh chứng)

| Ca phá thử | Dự đoán | Kết quả thật | Giải thích | Ảnh minh chứng |
| --- | --- | --- | --- | --- |
| **PT1:** `POST` thiếu `answerText` (hoặc `priority = 9`) | API từ chối `400 Bad Request`, không vào hàng đợi | `400 Bad Request` với thông báo lỗi rõ ràng | Đã kiểm tra đầu vào ở `Submission.Api` trước khi publish | ![PT1](anh/PT1.png) |
| **PT2:** `POST` JSON hỏng `{ abc` | Minimal API từ chối `400` | `400 Bad Request`, hàng đợi `Ready = 0` | ASP.NET Core từ chối khi bind body không hợp lệ | ![PT2](anh/PT2.png) |
| **PT3:** Tắt `Grading.Worker` rồi nộp 3 bài, sau đó bật lại | Bài không mất, nằm chờ ở `Ready = 3`, bật lại chấm tiếp | API vẫn trả `202`; RabbitMQ giữ `Ready = 3` (PT3a); bật worker lại chấm đủ 3 bài (PT3b) | Hàng đợi tách rời thời gian (*temporal decoupling*) | ![PT3a](anh/PT3a.png) ![PT3b](anh/PT3b.png) |
| **PT4:** Tắt `W1` giữa lúc đang chấm (`GRADING_DELAY_SECONDS=10`), bật `W2` | Thông điệp quay lại hàng đợi, `W2` nhận lại | `W1` cầm `Unacked = 1` (PT4a); kill `W1` → `Ready = 1` và `W2` nhận với cờ `GIAO LAI` (PT4b) | Nhờ `autoAck: false`, broker chỉ xóa khi nhận `ACK` | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |
