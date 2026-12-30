# Bài 6 – Phần 2 (PI 6.2): TaskQueueDemo (RabbitMQ & Worker Service)
Sinh viên: Vàng Thị Sinh - DTC241200007

## Cấu trúc thư mục

```text
TaskQueueDemo/
├── TaskQueueDemo.slnx
├── README.md
└── src/
    ├── Messaging.Contracts/
    │   └── TaskMessage.cs        # QueueNames + record TaskMessage 
    ├── MessageSender/
    │   └── Program.cs            # Producer gửi JSON vào RabbitMQ 
    └── TaskProcessor/
        ├── Program.cs            # Worker Service + Connection singleton, tự phục hồi 
        ├── QueueWorker.cs        # Consumer: autoAck:false, ack/nack 3 trường hợp, prefetch, ưu tiên 
        └── appsettings.json      # Cấu hình RabbitMQ & Worker 
```

## Hướng dẫn chạy trên VS Code

Mở thư mục `TaskQueueDemo` trong VS Code và mở các terminal PowerShell:

### 1. Bật RabbitMQ bằng Docker (Cửa sổ 1)

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Mở trang quản trị RabbitMQ tại: http://localhost:15672 (tài khoản `guest` / `guest`).

### 2. Build solution

```powershell
dotnet build TaskQueueDemo.slnx
```

### 3. Kiểm tra Bước 4 – Gửi 5 việc khi chưa bật worker

```powershell
dotnet run --project src/MessageSender -- 5
```

- Kiểm tra tab **Queues** trên http://localhost:15672: hàng đợi `demo.task.queue` có `Ready = 5`, `Unacked = 0`.
- Hoặc kiểm tra qua dòng lệnh:

```powershell
docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged durable
```

### 4. Kiểm tra Bước 6–7 – Chạy 2 worker chia việc, thử lỗi tạm và thông điệp hỏng

Mở **Cửa sổ 3 (Worker W1)**:

```powershell
dotnet run --project src/TaskProcessor
```

Mở **Cửa sổ 4 (Worker W2)**:

```powershell
dotnet run --project src/TaskProcessor -- --Worker:Name=W2
```

Quay lại **Cửa sổ 2** để thử các kịch bản:

```powershell
# 1) Gửi 5 việc bình thường -> W1 và W2 tự chia việc nhờ prefetchCount = 1
dotnet run --project src/MessageSender -- 5

# 2) Gửi 1 việc lỗi tạm -> worker nhận lần đầu sẽ nack(requeue: true), worker khác nhận lại với nhãn (GIAO LAI)
dotnet run --project src/MessageSender -- 1 tam-thoi

# 3) Gửi thông điệp JSON hỏng -> worker từ chối bằng nack(requeue: false)
dotnet run --project src/MessageSender -- hong

# 4) Luyện tập PI 6.2: gửi 3 việc mức ưu tiên 3 -> worker in "(uu tien 3)" và xử lý trong 1 giây thay vì 2 giây
dotnet run --project src/MessageSender -- 3 gap 3
```

Nhấn `Ctrl+C` ở cửa sổ worker để xem dòng tổng kết: `Dung worker: <Done> viec xong, <Nack> lan nack`.

### 5. Đổi địa chỉ RabbitMQ bằng biến môi trường (PowerShell)

```powershell
$env:RabbitMQ__HostName="10.0.0.5"
```

## Phá thử (Trang 42)

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| --- | --- | --- | --- |
| Đặt `autoAck: true`, tắt worker khi đang xử lý | Thông điệp đang làm dở có thể bị mất vì broker đã tự xác nhận trước khi xử lý xong | Thông điệp MẤT (3 → 2) | Broker xóa ngay khi giao |
| Quên gọi `BasicAckAsync` | Thông điệp bị giữ ở trạng thái Unacked, không mất khỏi hàng đợi và quay lại Ready khi tắt worker | Unacked tăng mãi; tắt worker → về Ready | Broker chờ xác nhận |
| Bên nhận gõ sai tên hàng đợi | Không báo lỗi nhưng worker không nhận được việc nào vì đang lắng nghe hàng đợi khác | Không lỗi; worker chờ mãi; 2 hàng đợi | Khai báo = tạo mới |
| Khai báo lại `durable: false` | RabbitMQ báo lỗi vì cấu hình `durable` khác với hàng đợi đã tồn tại | `406 PRECONDITION_FAILED` | Cùng tên phải cùng tham số |
| `docker restart` broker | Hàng đợi và thông điệp có `Persistent = true` vẫn còn, thông điệp không bền sẽ bị mất | Persistent còn; không Persistent mất | Chỉ thông điệp bền ghi đĩa |
| Tắt RabbitMQ rồi chạy `MessageSender` | Producer không kết nối được tới broker và ném ngoại lệ lỗi kết nối | `BrokerUnreachableException` | Không có broker thì không gửi được |
