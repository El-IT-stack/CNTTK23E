# Bài 6 — Phần thực hành 1: TaskQueueDemo

Minh họa xử lý bất đồng bộ với **RabbitMQ** và **.NET Worker Service** (`autoAck: false`, `ack/nack`, `prefetchCount: 1`, cấu hình qua `appsettings.json`/biến môi trường/đối số dòng lệnh, và mức ưu tiên `Priority` 1–3).

## Cấu trúc solution

- `src/Messaging.Contracts`: Chứa tên hàng đợi (`QueueNames.TaskQueue = "demo.task.queue"`) và hợp đồng `TaskMessage(TaskId, TaskName, Priority, CreatedAt)`.
- `src/MessageSender`: Producer (console) khai báo queue `durable: true` và publish JSON (`Persistent = true`).
- `src/TaskProcessor`: Consumer (`BackgroundService`) dùng `IConnection` singleton (`AutomaticRecoveryEnabled = true`), `BasicQosAsync(prefetchCount: 1)`, và xử lý 3 nhánh `ack` / `nack (requeue: true)` / `nack (requeue: false)`.

## Cách chạy kiểm tra

### 1. Bật RabbitMQ (Cửa sổ 1)

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Trang quản trị: `http://localhost:15672` (`guest` / `guest`).

### 2. Gửi việc khi chưa có worker (Bước 4)

```powershell
dotnet run --project src/MessageSender -- 5
```

Kiểm tra tab **Queues** trên `http://localhost:15672`: `demo.task.queue` có `Ready = 5`, `Unacked = 0`.

### 3. Chạy 2 worker chia việc & test `ack / nack` (Bước 6–7)

```powershell
# Cửa sổ 3 (W1)
dotnet run --project src/TaskProcessor

# Cửa sổ 4 (W2)
dotnet run --project src/TaskProcessor -- --Worker:Name=W2
```

Gửi các ca kiểm tra ở Cửa sổ 2:

```powershell
# 5 việc bình thường (W1 và W2 chia nhau)
dotnet run --project src/MessageSender -- 5

# Lỗi tạm thời -> nack requeue=true -> GIAO LAI
dotnet run --project src/MessageSender -- 1 tam-thoi

# Thông điệp hỏng -> nack requeue=false -> loại bỏ
dotnet run --project src/MessageSender -- hong

# Luyện tập PI 6.2: ưu tiên mức 3 xử lý 1 giây thay vì 2 giây
dotnet run --project src/MessageSender -- 3 gap 3
```

Khi nhấn `Ctrl+C` dừng worker, log in tổng số việc đã làm và tổng số lần `nack`.

## Phá thử (Slide 42)

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| --- | --- | --- | --- |
| Đặt `autoAck: true`, tắt worker khi đang xử lý | Thông điệp sẽ bị mất vì broker xóa ngay khi giao | Thông điệp MẤT (3 → 2) | Broker xóa ngay khi giao, không đợi worker xử lý xong |
| Quên gọi `BasicAckAsync` | Unacked tăng lên và không giảm; tắt worker thì việc quay lại Ready | Unacked tăng mãi; tắt worker → về Ready | Broker giữ trạng thái Unacked để chờ xác nhận |
| Bên nhận gõ sai tên hàng đợi | Worker không báo lỗi nhưng không nhận được việc | Không lỗi; worker chờ mãi; có 2 hàng đợi | `QueueDeclareAsync` tự tạo mới hàng đợi nếu khác tên |
| Khai báo lại `durable: false` | Broker từ chối vì xung đột cấu hình queue cũ | `406 PRECONDITION_FAILED` | Hàng đợi cùng tên bắt buộc phải cùng tham số |
| `docker restart` broker | Tin `Persistent` còn, tin thường bị mất | Persistent còn; không Persistent mất | Chỉ thông điệp `Persistent = true` được ghi xuống đĩa |
| Tắt RabbitMQ rồi chạy `MessageSender` | Kết nối thất bại, ném ngoại lệ | `BrokerUnreachableException` | Không có broker lắng nghe cổng 5672 nên không gửi được |

## Ảnh minh chứng

- Bước 1 (Docker / RabbitMQ): [Buoc1.png](../anh/Buoc1.png)
- Build solution: [build.png](../anh/build.png)
- Bước 4 & Kiểm tra chạy thật: [b4.png](../anh/b4.png), [b4(1).png](../anh/b4(1).png), [b4(2).png](../anh/b4(2).png)
- Kiểm tra chạy `TaskQueueDemo` & `AsyncQueueSubmissionSystem` đều build 0 lỗi trên `.NET 10`.
