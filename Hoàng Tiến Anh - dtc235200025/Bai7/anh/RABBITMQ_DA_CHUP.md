# Ảnh chụp RabbitMQ thực tế

Chụp trực tiếp từ http://localhost:15672 ngày 23/12/2026, broker `rabbit@rmq-dtc235200025`. Không sửa nội dung hiển thị.

- RabbitMQ_B1_Overview.png: tổng quan broker; bổ sung ảnh lệnh Docker nếu đề yêu cầu B1 có cả terminal.
- RabbitMQ_B3_Bindings.png: demo.events, đủ order.*, user.*, #.
- RabbitMQ_B5_Connections.png: có Grading.Worker và Notification.Api mang MSSV.
- RabbitMQ_Queues.png: danh sách hàng đợi ở trạng thái chụp.
- RabbitMQ_NotificationQueue.png: chi tiết queue notification.

Để chụp B5, đã bật Grading.Worker và xử lý job đang chờ submission 2501, score=8, rồi dừng riêng tiến trình worker này sau khi chụp. Các dịch vụ và container khác được giữ nguyên. Ảnh Queues không phải ảnh PT2a Ready=2/Consumers=0; ca đó cần chạy riêng theo hướng dẫn.

Có thể chụp lại bằng `python scripts/capture-rabbitmq.py` nếu máy có Python, Playwright và Google Chrome. Đảm bảo broker và các subscriber/worker cần minh chứng đang chạy trước khi chụp.
