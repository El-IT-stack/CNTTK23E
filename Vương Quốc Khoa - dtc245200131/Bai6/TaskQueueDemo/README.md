# TaskQueueDemo — Thực hành RabbitMQ & Worker Service (Bài 6 - Phần 2)

Dự án minh họa 6 kỹ thuật cốt lõi lập trình RabbitMQ trong .NET 10 (Slides 27–45):
1. `ConnectionFactory` → `CreateConnectionAsync` (Singleton) → `CreateChannelAsync`.
2. `QueueDeclareAsync(durable: true, exclusive: false, autoDelete: false)` (idempotent ở cả hai phía).
3. Tuần tự hóa JSON → UTF-8 byte và gửi kèm `ContentType`, `MessageId`, `Persistent = true` qua Default Exchange `""`.
4. `BackgroundService` + `AsyncEventingBasicConsumer` + `BasicConsumeAsync(autoAck: false)`.
5. Ba nhánh xử lý `ack / nack`: xong → `BasicAckAsync`, lỗi tạm (`tam-thoi`) → `BasicNackAsync(requeue: true)`, JSON hỏng (`hong`) → `BasicNackAsync(requeue: false)`.
6. Cấu hình ngoài (`appsettings.json`, biến môi trường, đối số `--Worker:Name=W2`), `AutomaticRecoveryEnabled = true`, `BasicQosAsync(prefetchCount: 1)` và luyện tập ưu tiên `Priority 1..3` + thống kê khi dừng worker.

---

## 1. Cấu trúc thư mục

```text
TaskQueueDemo/
├─ TaskQueueDemo.slnx
├─ .gitignore
├─ README.md
└─ src/
   ├─ Messaging.Contracts/TaskMessage.cs     (QueueNames.TaskQueue + record TaskMessage)
   ├─ MessageSender/Program.cs               (Producer Console: gửi N việc, tam-thoi, hong, priority)
   └─ TaskProcessor/                         (Worker Service nền)
      ├─ appsettings.json                    (RabbitMQ:HostName, Worker:Name/DelaySeconds/PrefetchCount)
      ├─ Program.cs                          (Host + IConnection Singleton + AddHostedService<QueueWorker>)
      └─ QueueWorker.cs                      (Consumer + prefetch + 3 nhánh ack/nack + ưu tiên)
```

---

## 2. Hướng dẫn chạy kiểm thử

```powershell
# Cửa sổ 1: Chạy RabbitMQ qua Docker
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management

# Biên dịch Solution
cd TaskQueueDemo
dotnet build TaskQueueDemo.slnx

# Bước 4: Gửi 5 việc khi chưa bật worker -> kiểm tra http://localhost:15672 (Ready = 5)
dotnet run --project src/MessageSender -- 5

# Bước 6-7: Mở 2 cửa sổ chạy 2 worker chia việc
dotnet run --project src/TaskProcessor
dotnet run --project src/TaskProcessor -- --Worker:Name=W2

# Kiểm thử lỗi tạm (requeue=true), thông điệp hỏng (requeue=false) và ưu tiên 3 (delay 1s)
dotnet run --project src/MessageSender -- 1 tam-thoi
dotnet run --project src/MessageSender -- hong
dotnet run --project src/MessageSender -- 3 gap 3
```

---

## 3. Ảnh minh chứng kết quả (chụp trực tiếp trong Terminal IDE)

### Ảnh 1: Gửi 5 công việc khi chưa bật worker → `demo.task.queue` (`Ready = 5, Unacked = 0, durable = true`)
![TaskQueueDemo Ready 5](../AnhKetQua/02a-messagesender-ready-5.png)

### Ảnh 2: Hai worker `W1` và `W2` chia việc, xử lý `tam-thoi` (`nack, requeue=true` → `GIAO LAI`), `hong` (`nack, requeue=false`) và `gap 3` (`uu tien 3 -> 1s`)
![TaskQueueDemo Worker W1](../AnhKetQua/02b-taskprocessor-w1-ack-nack.png)
![TaskQueueDemo Worker W2](../AnhKetQua/02c-taskprocessor-w2-ack-nack.png)

---

## 4. Bảng phá thử `TaskQueueDemo` (Slide 42)

| Thao tác | Dự đoán trước khi chạy | Kết quả thật / Đối chiếu | Giải thích |
|---|---|---|---|
| Đặt `autoAck: true`, tắt worker khi đang xử lý | Thông điệp bị mất vì broker xóa ngay lúc giao | Thông điệp MẤT (`3 → 2`), không ai xử lý lại | `autoAck: true` khiến broker xóa ngay khi đẩy xuống mạng, không chờ worker làm xong. |
| Quên gọi `BasicAckAsync` | `Unacked` tăng dần; tắt worker thì việc quay lại `Ready` | `Unacked` tăng và giữ mãi; khi tắt worker quay về `Ready` | Broker giữ thông điệp ở trạng thái `Unacked` tới khi nhận ACK hoặc kênh đóng. |
| Bên nhận gõ sai tên hàng đợi | Không báo lỗi nhưng worker không nhận được việc | Không lỗi; worker chờ mãi; xuất hiện 2 hàng đợi trên trang `15672` | `QueueDeclareAsync` tự tạo hàng đợi mới nếu chưa tồn tại nên hai bên nói ở hai hàng đợi khác nhau. |
| Khai báo lại hàng đợi đã có với `durable: false` | RabbitMQ từ chối do xung đột tham số | Lỗi `406 PRECONDITION_FAILED - inequivalent arg 'durable'` | Cùng tên hàng đợi bắt buộc khớp tham số khai báo ở mọi phía. |
| `docker restart edusubmit-rabbitmq` | Thông điệp bền còn, không bền mất | Thông điệp đặt `Persistent = true` trong hàng đợi `durable: true` vẫn còn | Chỉ thông điệp đánh dấu `Persistent` trong hàng đợi bền mới được ghi xuống đĩa. |
| Tắt RabbitMQ rồi chạy `MessageSender` | Không kết nối được broker, văng ngoại lệ kết nối | `BrokerUnreachableException` | Không có broker chạy tại cổng `5672` nên không thể mở TCP connection. |
