# TaskQueueDemo – Xử lý bất đồng bộ với RabbitMQ và .NET Worker Service (Bài 6)

Bài thực hành **TaskQueueDemo** minh họa mô hình hàng đợi thông điệp bất đồng bộ (**Producer – Queue – Consumer**) bằng **C# / .NET 10**, **Worker Service (`BackgroundService`)** và **RabbitMQ.Client 7.2.2** theo giáo trình *Phát triển ứng dụng phân tán – Bài 6 (Mã nguồn 6.1–6.9)*.

---

## 1. Mục đích bài thực hành

- **Tách rời thời gian (Temporal Decoupling):** Bên gửi (`MessageSender`) bỏ công việc vào hàng đợi rồi kết thúc ngay mà không cần chờ bên nhận xử lý hay phải chạy cùng lúc với Worker.
- **Lưu trữ bền vững (Durability & Persistence):** Khai báo hàng đợi với `durable: true` và gửi thông điệp với `Persistent = true` để thông điệp được lưu lại khi chưa có Worker hoặc khi broker khởi động lại.
- **Đẩy thông điệp theo sự kiện (Notify / Push Consumer):** `TaskProcessor` dùng `AsyncEventingBasicConsumer` + `BasicConsumeAsync(autoAck: false)` để RabbitMQ chủ động đẩy thông điệp tới, không dùng vòng lặp polling.
- **Đảm bảo độ tin cậy (ACK / NACK & At-Least-Once):** Chỉ xác nhận `BasicAckAsync` sau khi xử lý xong; phân biệt lỗi tạm thời (`BasicNackAsync(..., requeue: true)`) và thông điệp hỏng (`BasicNackAsync(..., requeue: false)`).
- **Ưu tiên công việc:** Queue khai báo `x-max-priority = 3`; producer gắn `BasicProperties.Priority` để RabbitMQ ưu tiên việc khẩn trước việc thường đang chờ.
- **Chia tải công bằng (Competing Consumers & Prefetch):** Cấu hình `BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false)` để mỗi Worker chỉ giữ tối đa 1 công việc chưa xác nhận tại một thời điểm.
- **Quản lý cấu hình và vòng đời:** Đọc cấu hình từ `appsettings.json`, hỗ trợ biến môi trường và đối số dòng lệnh, dùng Singleton `IConnection` với `AutomaticRecoveryEnabled = true` (`NetworkRecoveryInterval = 10s`) và dừng gọn qua `CancellationToken`.

---

## 2. Kiến trúc Producer – Queue – Consumer

```text
+-----------------+       BasicPublishAsync       +------------------------------------+
|  MessageSender  | ----------------------------> |        RabbitMQ Broker :5672       |
|   (Producer)    |   exchange: "" (default)      |  Queue: demo.task.queue            |
+-----------------+   routingKey: demo.task.queue |  durable=true, Persistent=true     |
                      JSON UTF-8 (TaskMessage)    +-----------------+------------------+
                                                                    |
                                         BasicConsumeAsync          |  Push (autoAck: false)
                                         PrefetchCount = 1          |  Competing Consumers
                                                       +------------+------------+
                                                       |                         |
                                                       v                         v
                                             +-------------------+     +-------------------+
                                             | TaskProcessor W1  |     | TaskProcessor W2  |
                                             | (BackgroundSvc)   |     | (BackgroundSvc)   |
                                             +-------------------+     +-------------------+
                                                       |                         |
                                                       +------------+------------+
                                                                    |
                              +-------------------------------------+-------------------------------------+
                              |                                     |                                     |
                              v                                     v                                     v
                     [Xử lý thành công]                    [Lỗi tạm thời]                       [JSON hỏng / sai dữ liệu]
                  BasicAckAsync(tag, false)       BasicNackAsync(..., requeue: true)       BasicNackAsync(..., requeue: false)
                   -> Xóa khỏi hàng đợi            -> Trả lại hàng đợi giao lại             -> Từ chối, không lặp vô hạn
```

Hai tiến trình chỉ dùng chung **tên hàng đợi** (`QueueNames.TaskQueue = "demo.task.queue"`) và **hợp đồng dữ liệu** (`TaskMessage`) trong `Messaging.Contracts`.

---

## 3. Cấu trúc thư mục

```text
TaskQueueDemo/
├── .gitignore
├── README.md
├── TaskQueueDemo.slnx
└── src/
    ├── Messaging.Contracts/
    │   ├── Messaging.Contracts.csproj
    │   ├── QueueNames.cs               # Khai báo hằng số QueueNames.TaskQueue = "demo.task.queue"
    │   └── TaskMessage.cs              # Record hợp đồng TaskId, Description, Priority, CreatedAt, SimulateTransientError
    ├── MessageSender/
    │   ├── MessageSender.csproj        # Tham chiếu Messaging.Contracts, RabbitMQ.Client 7.2.2
    │   └── Program.cs                  # Producer: khai báo queue durable và gửi TaskMessage JSON UTF-8
    └── TaskProcessor/
        ├── TaskProcessor.csproj        # Worker SDK, tham chiếu Messaging.Contracts, RabbitMQ.Client 7.2.2
        ├── appsettings.json            # Cấu hình RabbitMQ:HostName và Worker (Name, DelaySeconds, PrefetchCount)
        ├── appsettings.Development.json
        ├── TaskProcessorOptions.cs     # RabbitMqOptions và WorkerOptions
        ├── QueueWorker.cs              # BackgroundService lắng nghe queue, xử lý 2s, Prefetch=1, ACK/NACK 3 nhánh
        └── Program.cs                  # Host.CreateApplicationBuilder, IConnection Singleton + AutomaticRecovery
```

---

## 4. Cách cài đặt và chạy

### Yêu cầu môi trường

- Docker Desktop (đang chạy)
- .NET SDK 10.0 (`dotnet --version`)

### Bước 1: Khởi động RabbitMQ bằng Docker

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

- Cổng kết nối AMQP: `localhost:5672`
- Trang quản trị Web: <http://localhost:15672> (tài khoản `guest`, mật khẩu `guest`)
- Queue phải được tạo với `x-max-priority = 3`. Nếu queue `demo.task.queue` cũ được tạo không có tham số này, chỉ khi queue đã rỗng và không có consumer, xóa queue đó trước để producer/worker tạo lại với cấu hình mới.

### Bước 2: Build solution

Chạy trong thư mục `TaskQueueDemo`:

```powershell
dotnet build TaskQueueDemo.slnx
```

### Bước 3: Gửi công việc khi chưa chạy Worker

```powershell
dotnet run --project src/MessageSender -- 5
```

Kiểm tra trên <http://localhost:15672> (tab **Queues** → `demo.task.queue`) hoặc dòng lệnh: `Ready = 5`, `Unacked = 0`, `Total = 5`.

### Bước 4: Chạy 1 hoặc nhiều Worker xử lý nền

Terminal Worker 1 (đọc `Worker:Name = "W1"` từ `appsettings.json`):

```powershell
dotnet run --project src/TaskProcessor
```

Terminal Worker 2 (ghi đè tên qua đối số dòng lệnh):

```powershell
dotnet run --project src/TaskProcessor -- --Worker:Name=W2
```

Ghi đè địa chỉ RabbitMQ bằng biến môi trường (PowerShell):

```powershell
$env:RabbitMQ__HostName = "127.0.0.1"
$env:Worker__Name = "W_ENV"
dotnet run --project src/TaskProcessor
```

---

## 5. Các lệnh kiểm tra nhanh

| Mục đích kiểm tra | Lệnh thực hiện | Kết quả mong đợi |
|---|---|---|
| Gửi 5 công việc bình thường | `dotnet run --project src/MessageSender -- 5` | Gửi `TASK-0001`..`TASK-0005`, không có worker thì `Ready = 5` |
| Kiểm tra hàng đợi bằng CLI | `docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged messages durable` | Hiển thị `demo.task.queue`, `durable = true`, số `Ready`/`Unacked` |
| Kiểm tra consumer & prefetch | `docker exec edusubmit-rabbitmq rabbitmqctl list_consumers` | `ack_required = true`, `prefetch_count = 1` cho mỗi Worker |
| Thử lỗi tạm thời (requeue) | `dotnet run --project src/MessageSender -- 1 tam-thoi` | Lần đầu Worker báo `loi tam thoi -> nack, requeue=true`; lần giao lại in `(GIAO LAI)` và `ack` |
| Thử JSON hỏng (loại bỏ) | `dotnet run --project src/MessageSender -- hong` | Worker log `Thong diep hong, tu choi (nack, requeue=false)` và xóa khỏi hàng đợi |
| Thử dữ liệu rỗng không hợp lệ | `dotnet run --project src/MessageSender -- invalid-data` | Worker log từ chối `nack, requeue=false`, không lặp vô hạn |
| Thử mức ưu tiên 3 (1s) | `dotnet run --project src/MessageSender -- 3 gap 3` | Worker in `(uu tien 3)` và xử lý mỗi việc `1s` thay vì `2s` |

---

## 6. Kết quả kiểm thử thực tế 8 bước

Tất cả 8 bước đã được biên dịch và chạy kiểm thử thực tế với container `edusubmit-rabbitmq` (`rabbitmq:3-management`, RabbitMQ 3.13.7):

1. **Bước 1 – Bật RabbitMQ:** Container `edusubmit-rabbitmq` chạy thành công (`Server startup complete; 5 plugins started`), cổng TCP `5672` mở và trang quản trị `http://localhost:15672` xác thực thành công với `guest/guest`.
2. **Bước 2 – Tạo Solution:** Solution `TaskQueueDemo.slnx` gồm 3 project `Messaging.Contracts`, `MessageSender`, `TaskProcessor`; gói `RabbitMQ.Client` 7.2.2 cài cho 2 project gửi/nhận; `dotnet build` đạt `0 Warning(s), 0 Error(s)`.
3. **Bước 3 – Hợp đồng thông điệp:** Tạo `QueueNames.cs` (`demo.task.queue`) và `TaskMessage.cs` (`TaskId`, `Description`, `Priority`, `CreatedAt`, `SimulateTransientError`); tuần tự hóa/giải tuần tự hóa JSON ổn định.
4. **Bước 4 – MessageSender:** Gửi 5 công việc (`TASK-0001`..`TASK-0005`, 140–141 byte/thông điệp) khi chưa chạy Worker; `rabbitmqctl list_queues` xác nhận `demo.task.queue`: `Ready = 5`, `Unacked = 0`, `Total = 5`, `durable = true`.
5. **Bước 5 – Worker Service:** `TaskProcessor` dùng `Host.CreateApplicationBuilder`, `IConnection` Singleton, `AddHostedService<QueueWorker>()`, mở connection `TaskProcessor-W1` và channel lắng nghe `demo.task.queue`.
6. **Bước 6 – Consumer:** `AsyncEventingBasicConsumer` đăng ký `ReceivedAsync`, `BasicConsumeAsync(autoAck: false)`, giải mã UTF-8 và `TaskMessage`, chờ xử lý `2s` xong mới gọi `BasicAckAsync`.
7. **Bước 7 – ACK / NACK & Prefetch:**
   - Chạy đồng thời `W1` và `W2` với `PrefetchCount = 1`: thời điểm đang xử lý 5 việc, hàng đợi ghi nhận `Ready = 2, Unacked = 2, Consumers = 2`. Hai Worker chia đều không trùng: `W1` nhận `TASK-0001, TASK-0003, TASK-0005`; `W2` nhận `TASK-0002, TASK-0004`.
   - Thử `1 tam-thoi`: `W1` trả `nack, requeue=true`; RabbitMQ giao lại cho `W2` với cờ `Redelivered` (`(GIAO LAI)`), `W2` xử lý `2s` và `ack`.
   - Thử `hong` (`{ day-khong-phai-json`) và `invalid-data`: Worker từ chối `nack, requeue=false`. Hàng đợi sau đó về `Ready = 0, Unacked = 0`.
8. **Bước 8 – Cấu hình & vòng đời:**
   - Đọc mặc định từ `appsettings.json` (`HostName=localhost`, `Name=W1`, `DelaySeconds=2`, `PrefetchCount=1`).
   - Ghi đè qua biến môi trường (`RabbitMQ__HostName=127.0.0.1`, `Worker__Name=W_ENV`) và đối số dòng lệnh (`--Worker:Name=W2`) hoạt động đúng.
   - Bật `AutomaticRecoveryEnabled = true` (`NetworkRecoveryInterval = 10s`).
   - Gửi tín hiệu dừng qua `CancellationToken` cho thấy Worker hủy consumer, đóng channel gọn, in thống kê `[W1] Dung worker: 5 viec xong, 2 lan nack` và thoát với mã `0`.

### Minh chứng kiểm thử thực tế (log chạy lệnh & trạng thái hàng đợi)

```text
> dotnet run --no-build --project src/MessageSender -- 5
[09:51:52.492] Da gui TASK-0001: Cham bai 1 (priority=1, 141 byte)
...
[09:51:52.499] Da gui TASK-0005: Cham bai 5 (priority=1, 141 byte)
Xong. Da dua 5 cong viec vao 'demo.task.queue' tai localhost. Khong cho ai xu ly!

> docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged messages consumers durable
demo.task.queue	5	0	5	0	true

# Khi bật đồng thời W1 và W2 (PrefetchCount = 1):
demo.task.queue	2	2	4	2	true

# Log W1:
[W1] Da ket noi localhost | queue='demo.task.queue' | autoAck=false | prefetchCount=1 | delay=2s
[W1] Nhan TASK-0001: Cham bai 1 (uu tien 1) -> dang xu ly 2s...
[W1] Xong TASK-0001 -> ack. Tong da xu ly: 1
[W1] Nhan TASK-0003: Cham bai 3 (uu tien 1) -> dang xu ly 2s...
[W1] Xong TASK-0003 -> ack. Tong da xu ly: 2
[W1] Nhan TASK-0005: Cham bai 5 (uu tien 1) -> dang xu ly 2s...
[W1] Xong TASK-0005 -> ack. Tong da xu ly: 3
[W1] TASK-0001 loi tam thoi -> nack, requeue=true (tra lai hang doi)
[W1] Thong diep hong, tu choi (nack, requeue=false): { day-khong-phai-json
[W1] Dung worker: 5 viec xong, 2 lan nack

# Log W2 (--Worker:Name=W2):
[W2] Da ket noi localhost | queue='demo.task.queue' | autoAck=false | prefetchCount=1 | delay=2s
[W2] Nhan TASK-0002: Cham bai 2 (uu tien 1) -> dang xu ly 2s...
[W2] Xong TASK-0002 -> ack. Tong da xu ly: 1
[W2] Nhan TASK-0004: Cham bai 4 (uu tien 1) -> dang xu ly 2s...
[W2] Xong TASK-0004 -> ack. Tong da xu ly: 2
[W2] Nhan TASK-0001: tam-thoi 1 (GIAO LAI) (uu tien 1) -> dang xu ly 2s...
[W2] Xong TASK-0001 -> ack. Tong da xu ly: 3
[W2] Dung worker: 4 viec xong, 1 lan nack

# Kết thúc xử lý:
demo.task.queue	0	0	0	0	true
```

### Bảng "Phá thử" kiểm chứng độ tin cậy

| Thao tác | Dự đoán | Kết quả thật quan sát được | Giải thích |
|---|---|---|---|
| Tắt (kill) `W1` giữa lúc đang xử lý `TASK-0001` (chưa ACK) | Thông điệp quay lại hàng đợi và được Worker khác xử lý | Khi `W1` giữ việc: `Ready=0, Unacked=1`; ngay khi tắt `W1`: `Ready=1, Unacked=0`; `W2` bật lên nhận `(GIAO LAI)` và `ack` | `autoAck: false` buộc broker chỉ xóa khi nhận ACK; mất kết nối TCP thì broker tự trả về `Ready` |
| Gửi thông điệp `tam-thoi` | Worker từ chối tạm và hàng đợi giao lại | `W1` log `nack, requeue=true`; `W2` nhận lại `(GIAO LAI)` rồi `ack` | `BasicNackAsync(..., requeue: true)` trả thông điệp về hàng đợi kèm cờ `Redelivered = true` |
| Gửi JSON hỏng `{ day-khong-phai-json` | Worker bắt lỗi parse và bỏ qua | `W1` log `Thong diep hong, tu choi (nack, requeue=false)`, hàng đợi về `0` | `requeue: false` loại bỏ thông điệp lỗi khỏi hàng đợi, tránh vòng lặp lỗi vô hạn |
| Gửi 5 việc khi chưa bật Worker | Hàng đợi giữ toàn bộ 5 thông điệp | `Ready = 5, Unacked = 0, Total = 5, durable = true` | Producer tách rời thời gian với Consumer; RabbitMQ giữ thông điệp chờ Worker kết nối |
