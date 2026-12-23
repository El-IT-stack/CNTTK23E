# CHECKLIST KIỂM TRA DỰ ÁN – BÀI 6: TASKQUEUEDEMO

Danh sách kiểm tra từng bước cho bài thực hành **RabbitMQ và Worker Service (`TaskQueueDemo`)**. Đánh dấu `[x]` sau khi bạn đã tự chạy kiểm chứng thực tế trên máy.

---

## 1. Checklist khởi động RabbitMQ

- [ ] Đã kiểm tra Docker đang hoạt động (`docker version` hoặc Docker Desktop đang mở).
- [ ] Đã kiểm tra xem container `edusubmit-rabbitmq` có đang tồn tại/chạy hay chưa bằng `docker ps -a --filter "name=edusubmit-rabbitmq"` (không chạy trùng container nếu đã tồn tại).
- [ ] Đã khởi chạy RabbitMQ bằng lệnh:
  ```powershell
  docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
  ```
- [ ] Đã kiểm tra container `edusubmit-rabbitmq` ở trạng thái `Up`, mở cổng `5672` (AMQP) và `15672` (Management UI).
- [ ] Đã truy cập thành công RabbitMQ Management tại `http://localhost:15672` và đăng nhập với tài khoản `guest` / `guest`.

---

## 2. Checklist build Solution

- [ ] Đang đứng tại đúng thư mục dự án `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo`.
- [ ] Đã kiểm tra `TaskQueueDemo.slnx` chứa đủ 3 project: `Messaging.Contracts`, `MessageSender`, `TaskProcessor`.
- [ ] Đã chạy `dotnet restore` thành công, khôi phục đủ gói `RabbitMQ.Client` (`7.2.2`) và `Microsoft.Extensions.Hosting` (`10.0.14`).
- [ ] Đã chạy `dotnet build TaskQueueDemo.slnx` và nhận kết quả `Build succeeded.` với `0 Warning(s)`, `0 Error(s)`.

---

## 3. Checklist gửi thông điệp (`MessageSender`)

- [ ] Chưa bật `TaskProcessor` (hoặc tạm dừng Worker) nếu muốn quan sát trạng thái `Ready` tích lũy trên queue.
- [ ] Đã chạy lệnh gửi thông điệp:
  ```powershell
  dotnet run --project src/MessageSender -- 5 "Cham bai"
  ```
- [ ] Console hiển thị kết nối thành công `Da ket noi RabbitMQ tai localhost`.
- [ ] Console in đủ 5 dòng gửi từ `TASK-0001` đến `TASK-0005` kèm kích thước payload (byte).
- [ ] Kiểm tra trên RabbitMQ Management (`Queues and Streams`) thấy hàng đợi `demo.task.queue` đã được tạo với cờ `D` (`durable: true`).
- [ ] Cột `Ready` của `demo.task.queue` hiển thị đúng số lượng thông điệp đã gửi (ví dụ `5`).
- [ ] Kiểm tra thông điệp (tùy chọn bằng *Get messages* trong UI) thấy đúng định dạng JSON của `TaskMessage`, `content_type: application/json`, `message_id: TASK-0001...`, và `delivery_mode: 2` (`Persistent = true`).

---

## 4. Checklist Worker nhận thông điệp (`TaskProcessor`)

- [ ] Đã chạy Worker Service từ thư mục gốc bằng lệnh:
  ```powershell
  dotnet run --project src/TaskProcessor
  ```
- [ ] Console in thông báo khởi động `Worker dang cho thong diep tu RabbitMQ...`.
- [ ] Console lần lượt hiển thị log nhận thông điệp `[W1] Nhan TASK-0001: Cham bai 1` ... `[W1] Nhan TASK-0005: Cham bai 5`.
- [ ] Mỗi thông điệp có thời gian xử lý khoảng `2` giây theo cấu hình `Worker:DelaySeconds` trong `src/TaskProcessor/appsettings.json`.
- [ ] Sau khi xử lý xong toàn bộ, queue `demo.task.queue` trên RabbitMQ Management trở về `Ready = 0`, `Unacked = 0`, `Total = 0`.

---

## 5. Checklist ACK / NACK

- [ ] Trong `src/TaskProcessor/QueueWorker.cs`, consumer được đăng ký với `autoAck: false`.
- [ ] Khi xử lý thành công, Worker gọi `BasicAckAsync(ea.DeliveryTag, multiple: false)` và ghi log `[W1] Xong TASK-xxxx -> ACK`.
- [ ] Khi payload JSON sai định dạng hoặc rỗng (`JsonException`), Worker gọi `BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false)` để từ chối thông điệp hỏng.
- [ ] Khi gặp lỗi ngoại lệ lúc xử lý (`Exception`), Worker gọi `BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true)` để đưa thông điệp về queue thử lại.
- [ ] Khi nhấn `Ctrl + C` dừng Worker giữa chừng lúc đang xử lý một task, thông điệp chưa được ACK tự động quay lại trạng thái `Ready` trên RabbitMQ Management (không bị mất việc).

---

## 6. Checklist Prefetch

- [ ] Trong `src/TaskProcessor/appsettings.json`, đã cấu hình `"PrefetchCount": 1` trong mục `Worker`.
- [ ] Trong `src/TaskProcessor/QueueWorker.cs`, đã gọi `await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: prefetchCount, global: false);` trước `BasicConsumeAsync`.
- [ ] Khi `TaskProcessor` đang xử lý 1 công việc trong lúc queue còn nhiều việc chờ, RabbitMQ Management hiển thị tối đa `Unacked = 1` cho consumer này.
- [ ] (Tùy chọn) Khi chạy đồng thời 2 instance (`dotnet run --project src/TaskProcessor` và `dotnet run --project src/TaskProcessor -- --Worker:Name=W2`), công việc được chia luân phiên giữa `W1` và `W2` thay vì dồn hết về 1 worker.

---

## 7. Checklist README và ảnh minh chứng

- [x] Đã kiểm tra đầy đủ nội dung các phần (Phần 1 → Phần 10) trong `README.md`.
- [x] Đã chạy `.\CaptureEvidence.ps1` để kiểm tra danh sách ảnh minh chứng.
- [x] Đã cập nhật đủ **13 ảnh** (trong đó ảnh `09` chia thành `09.1` và `09.2`) trong `screenshots/`:
  - [x] `screenshots/01-rabbitmq-running.png`
  - [x] `screenshots/02-solution-structure.png`
  - [x] `screenshots/03-task-message.png`
  - [x] `screenshots/04-build-success.png`
  - [x] `screenshots/05-message-sender.png`
  - [x] `screenshots/06-queue-ready.png`
  - [x] `screenshots/07-worker-service.png`
  - [x] `screenshots/08-consumer-running.png`
  - [x] `screenshots/09.1-ack-nack.png`
  - [x] `screenshots/09.2-ack-nack.png`
  - [x] `screenshots/10-prefetch.png`
  - [x] `screenshots/11-worker-completed.png`
  - [x] `screenshots/12-queue-empty.png`
- [x] Đã chạy lại `.\CaptureEvidence.ps1` và thấy báo `Đã có ảnh hợp lệ: 13`, `Còn thiếu: 0`.
- [x] Đã cập nhật trạng thái trong Phần 9 & Phần 10 của `README.md` (`[ĐÃ CÓ ẢNH MINH CHỨNG]` và kết quả thực nghiệm tương ứng).

---

## 8. Checklist trước khi nộp GitHub

- [ ] Kiểm tra không còn tiến trình `TaskProcessor` hay `MessageSender` chạy ngầm khóa file.
- [ ] Kiểm tra file `.gitignore` (nếu có repo Git) để tránh commit nhầm thư mục `bin/`, `obj/`, `.vs/`, hoặc file tạm không cần thiết (và xóa bớt thư mục `images/` nếu không muốn lưu trùng với `screenshots/`).
- [x] Kiểm tra tất cả đường dẫn ảnh trong `README.md` đều là đường dẫn tương đối (`screenshots/01-...png` đến `screenshots/12-...png`, gồm `09.1` và `09.2`) và khớp với tên file thực tế.
- [ ] Chạy lại `dotnet build TaskQueueDemo.slnx` lần cuối trước khi commit/push để chắc chắn mã nguồn sạch lỗi.
- [ ] Dừng container Docker `edusubmit-rabbitmq` nếu không dùng nữa (`Ctrl + C` ở terminal Docker hoặc `docker stop edusubmit-rabbitmq`).
