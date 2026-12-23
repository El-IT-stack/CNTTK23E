# TaskQueueDemo — Phần 2: RabbitMQ và Worker Service

## 1. Cấu trúc solution
- `Messaging.Contracts`: Chứa hằng số tên hàng đợi (`QueueNames.TaskQueue = "demo.task.queue"`) và record `TaskMessage`.
- `MessageSender` (Producer): Console app kết nối RabbitMQ, khai báo hàng đợi bền (`durable: true`), gửi thông điệp JSON kèm `Persistent = true`.
- `TaskProcessor` (Consumer): Worker Service (`BackgroundService`) lắng nghe hàng đợi với `autoAck: false`, `BasicQosAsync(prefetchCount: 1)`, xử lý xong mới `BasicAckAsync`, lỗi tạm `BasicNackAsync(requeue: true)`, thông điệp hỏng `BasicNackAsync(requeue: false)`.

## 2. Minh chứng chạy thực tế
- Trang quản trị RabbitMQ (`http://localhost:15672`) tab **Queues** khi gửi 5 việc trước khi bật worker (`Ready = 5`):
  - ![Queue Ready](images/image.png)
  - ![Minh chứng 1](images/image1.png)
  - ![Minh chứng 2](images/image2.png)
  - ![Minh chứng 3](images/image3.png)
  - ![Minh chứng 4](images/image4.png)
  - ![Minh chứng 5](images/image5.png)
  - ![Minh chứng 6](images/image6.png)
  - ![Minh chứng 7](images/image7.png)

## 3. Phá thử
| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| :--- | :--- | :--- | :--- |
| Đặt `autoAck: true`, tắt worker khi đang xử lý | Thông điệp bị mất | Thông điệp MẤT (`3 -> 2`) | Broker xóa thông điệp ngay khi vừa giao cho worker, không chờ xử lý xong |
| Quên gọi `BasicAckAsync` | Thông điệp kẹt ở Unacked | `Unacked` tăng mãi; tắt worker thì quay về `Ready` | Broker giữ thông điệp chờ xác nhận; khi kết nối đóng mới trả lại hàng đợi |
| Bên nhận gõ sai tên hàng đợi | Không nhận được việc | Không lỗi; worker chờ mãi; xuất hiện 2 hàng đợi | `QueueDeclareAsync` tự tạo hàng đợi mới nếu tên chưa tồn tại |
| Khai báo lại cùng tên với `durable: false` | Lỗi không khớp cấu hình | Lỗi `406 PRECONDITION_FAILED` | Hàng đợi cùng tên bắt buộc phải khai báo cùng tham số |
| `docker restart` broker | Thông điệp không bền sẽ mất | `Persistent` còn; không `Persistent` mất | Chỉ thông điệp đánh dấu `Persistent = true` được ghi xuống đĩa |
| Tắt RabbitMQ rồi chạy `MessageSender` | Lỗi kết nối | `BrokerUnreachableException` | Không có broker đang chạy thì producer không thể gửi thông điệp |
