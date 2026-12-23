# Bài 6 – RabbitMQ và xử lý bất đồng bộ

Sinh viên: **Thàng Xuân Lập** (`dtc245200571`)

## Nội dung

- [Phần 2 – TaskQueueDemo](./TaskQueueDemo/README.md): producer, RabbitMQ, Worker Service, ACK/NACK, prefetch và cấu hình.
- [Phần 3 – AsyncQueueSubmissionSystem](./AsyncQueueSubmissionSystem/README.md): Contracts, Submission API, RabbitMQ publisher, Grading Worker, BT1–BT4 và requests.
- [Kết quả kiểm chứng](./Evidence/validation-results.md): ghi lại các lượt build và kiểm thử thực tế trong phiên chuẩn bị nộp.

## Trạng thái và giới hạn

- Cả hai solution đã build thành công.
- RabbitMQ đã được kiểm tra với gửi/nhận, ACK/NACK; API đã được kiểm tra các phản hồi 202, 400 và 404; worker chấm bài và queue được xác nhận đã rỗng sau xử lý.
- Ưu tiên AMQP mức 1–3 đã được cấu hình và kiểm thử trên cả hai queue: message mức 3 được giao trước message mức 1 khi cả hai cùng chờ.
- API hiện giữ trạng thái `Processing` trong bộ nhớ; Worker chưa gửi kết quả/điểm ngược lại API. `Notification.Worker` và fanout event cho BT4 chưa triển khai.
- Không có ảnh chụp màn hình minh chứng riêng cho Bài 6; thư mục Evidence ghi các kết quả lệnh đã quan sát, không thay thế ảnh chụp.

Các thư mục `bin/`, `obj/` và `.vs/` được loại khỏi nội dung nộp.
