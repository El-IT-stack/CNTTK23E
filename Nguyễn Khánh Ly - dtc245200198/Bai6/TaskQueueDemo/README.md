# Bài 6 – RabbitMQ và Worker Service (`TaskQueueDemo`)

**Sinh viên:** Nguyễn Khánh Ly — `dtc245200198`  
**Môn học:** Phát triển ứng dụng phân tán

> Tài liệu hướng dẫn, mô tả kiến trúc, quy trình vận hành và thu thập minh chứng thực hành cho solution **TaskQueueDemo** sử dụng **.NET 10**, **RabbitMQ.Client 7.2.2**, **Docker** và **Worker Service**.

---

## Mục lục

1. [Phần 1. Giới thiệu](#phần-1-giới-thiệu)
2. [Phần 2. Công nghệ sử dụng](#phần-2-công-nghệ-sử-dụng)
3. [Phần 3. Cấu trúc thư mục](#phần-3-cấu-trúc-thư-mục)
4. [Phần 4. Cài đặt và khởi chạy RabbitMQ](#phần-4-cài-đặt-và-khởi-chạy-rabbitmq)
5. [Phần 5. Khởi tạo và Build Solution](#phần-5-khởi-tạo-và-build-solution)
6. [Phần 6. Chức năng MessageSender](#phần-6-chức-năng-messagesender)
7. [Phần 7. Chức năng TaskProcessor](#phần-7-chức-năng-taskprocessor)
8. [Phần 8. Quy trình hoạt động](#phần-8-quy-trình-hoạt-động)
9. [Phần 9. Kết quả thực nghiệm](#phần-9-kết-quả-thực-nghiệm)
10. [Phần 10. Hình ảnh minh chứng](#phần-10-hình-ảnh-minh-chứng)
11. [Phần 11. Kết luận](#phần-11-kết-luận)

---

## Phần 1. Giới thiệu

- **Tên bài thực hành:** Bài 6 – RabbitMQ và Worker Service.
- **Tên solution:** `TaskQueueDemo` (`TaskQueueDemo.slnx`).
- **Hàng đợi sử dụng:** `demo.task.queue`.

### Mục tiêu bài thực hành

- Hiểu mô hình xử lý công việc bất đồng bộ theo kiến trúc **Producer – Queue – Consumer (Worker)** với RabbitMQ.
- Làm quen với thư viện **RabbitMQ.Client 7.2.2** (API bất đồng bộ hoàn toàn với `async`/`await`).
- Xây dựng **Worker Service** trên nền tảng `.NET 10` (`BackgroundService`) để nhận và xử lý công việc chạy nền.
- Nắm vững các cơ chế đảm bảo độ tin cậy của hàng đợi thông điệp: `durable` queue, `Persistent` message, `MessageId`, `PrefetchCount` (`BasicQosAsync`), `BasicAckAsync` và `BasicNackAsync`.

### Mô tả bài toán xử lý công việc bất đồng bộ bằng RabbitMQ

Trong các hệ thống thực tế, những tác vụ tốn nhiều thời gian xử lý (ví dụ: chấm bài tự động, xuất báo cáo, gửi email hàng loạt, xử lý file) nếu thực hiện đồng bộ trực tiếp sẽ gây nghẽn và giảm khả năng phản hồi của ứng dụng.

Giải pháp là tách quy trình thành hai phần giao tiếp qua hàng đợi **RabbitMQ**:
1. Phía gửi (**Producer**) đóng gói thông tin công việc thành thông điệp JSON và đẩy nhanh vào hàng đợi `demo.task.queue`.
2. Phía xử lý (**Consumer / Worker Service**) chạy ngầm, lấy từng công việc từ hàng đợi ra xử lý độc lập theo tốc độ và giới hạn tải (`PrefetchCount`) của mình, rồi gửi xác nhận (`ACK`/`NACK`) về RabbitMQ.

Nhờ vậy, công việc được lưu giữ an toàn trong hàng đợi ngay cả khi Worker chưa bật hoặc tạm dừng giữa chừng, đồng thời có thể mở rộng thêm nhiều Worker cùng xử lý song song.

### Vai trò của từng project trong Solution

1. **`Messaging.Contracts`** (`Class Library`):
   - Định nghĩa hằng số tên hàng đợi dùng chung `QueueNames.TaskQueue = "demo.task.queue"` và kiểu dữ liệu hợp đồng `TaskMessage`.
   - Đảm bảo `MessageSender` và `TaskProcessor` dùng thống nhất cấu trúc dữ liệu và tên hàng đợi.
2. **`MessageSender`** (`Console Application`):
   - Đóng vai trò **Producer**.
   - Nhận số lượng công việc và tên công việc từ tham số dòng lệnh, kết nối tới RabbitMQ, khai báo queue `demo.task.queue`, tuần tự tạo `TaskMessage`, serialize sang JSON và publish vào RabbitMQ.
3. **`TaskProcessor`** (`Worker Service`):
   - Đóng vai trò **Consumer** chạy nền với `QueueWorker : BackgroundService`.
   - Kết nối tới RabbitMQ (có bật `AutomaticRecoveryEnabled`), cấu hình `PrefetchCount`, đăng ký `AsyncEventingBasicConsumer` lắng nghe `demo.task.queue`, deserialize JSON, mô phỏng xử lý tác vụ theo thời gian cấu hình, ghi log và phản hồi `ACK`/`NACK`.

---

## Phần 2. Công nghệ sử dụng

| Thành phần | Phiên bản / Chi tiết trong dự án | Vai trò |
| :--- | :--- | :--- |
| **.NET** | `.NET 10` (`net10.0`, kiểm tra với SDK `10.0.403`) | Nền tảng phát triển và chạy ứng dụng |
| **C#** | Ngôn ngữ lập trình chính (`ImplicitUsings`, `Nullable` bật) | Viết logic Producer, Consumer và Contracts |
| **RabbitMQ** | Image Docker `rabbitmq:3-management` | Message Broker lưu trữ và định tuyến hàng đợi |
| **RabbitMQ.Client** | `7.2.2` | Thư viện giao tiếp RabbitMQ cho .NET (API async) |
| **Docker** | Container tên `edusubmit-rabbitmq` (cổng `5672`, `15672`) | Đóng gói và khởi chạy nhanh RabbitMQ Server + Management UI |
| **Worker Service** | `Microsoft.NET.Sdk.Worker`, `Microsoft.Extensions.Hosting` `10.0.14` | Mô hình dịch vụ chạy nền (`BackgroundService`) |
| **JSON** | `System.Text.Json.JsonSerializer` | Tuần tự hóa / giải tuần tự hóa `TaskMessage` |

---

## Phần 3. Cấu trúc thư mục

Cấu trúc thư mục thực tế tại `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo`:

```text
TaskQueueDemo/
├── .gitignore                                # Loại trừ bin/, obj/, .vs/ khỏi Git
├── README.md                                 # Tài liệu hướng dẫn và báo cáo bài thực hành
├── CHECKLIST.md                              # Danh sách kiểm tra từng bước thực hiện và nộp bài
├── CaptureEvidence.ps1                       # Script PowerShell kiểm tra ảnh minh chứng trong screenshots/
├── TaskQueueDemo.slnx                        # File Solution (.slnx) liên kết 3 project trong thư mục src/
├── screenshots/                              # Thư mục lưu 13 ảnh chụp màn hình minh chứng
│   ├── 01-rabbitmq-running.png
│   ├── 02-solution-structure.png
│   ├── 03-task-message.png
│   ├── 04-build-success.png
│   ├── 05-message-sender.png
│   ├── 06-queue-ready.png
│   ├── 07-worker-service.png
│   ├── 08-consumer-running.png
│   ├── 09.1-ack-nack.png
│   ├── 09.2-ack-nack.png
│   ├── 10-prefetch.png
│   ├── 11-worker-completed.png
│   └── 12-queue-empty.png
└── src/
    ├── Messaging.Contracts/
    │   ├── Messaging.Contracts.csproj        # Project thư viện dùng chung (net10.0)
    │   └── TaskMessage.cs                    # Định nghĩa QueueNames.TaskQueue và record TaskMessage
    ├── MessageSender/
    │   ├── MessageSender.csproj              # Project Console App tham chiếu Messaging.Contracts & RabbitMQ.Client 7.2.2
    │   └── Program.cs                        # Mã nguồn Producer gửi TaskMessage vào RabbitMQ
    └── TaskProcessor/
        ├── Properties/
        │   └── launchSettings.json           # Cấu hình profile chạy (DOTNET_ENVIRONMENT=Development)
        ├── appsettings.json                  # Cấu hình RabbitMQ:HostName, Worker (Name, DelaySeconds, PrefetchCount), Logging
        ├── appsettings.Development.json      # Cấu hình Logging cho môi trường Development
        ├── Program.cs                        # Khởi tạo Host, đăng ký IConnection singleton và QueueWorker
        ├── QueueWorker.cs                    # BackgroundService tiêu thụ, xử lý thông điệp và gửi ACK/NACK
        ├── TaskProcessor.csproj              # Project Worker Service (Microsoft.Extensions.Hosting 10.0.14, RabbitMQ.Client 7.2.2)
        └── Worker.cs                         # File mẫu mặc định từ template Worker (hiện không sử dụng)
```

### Giải thích các file quan trọng

- **`TaskQueueDemo.slnx`**: Khai báo solution gồm 3 project trong thư mục ảo `/src/`: `MessageSender`, `Messaging.Contracts`, `TaskProcessor`.
- **`src/Messaging.Contracts/TaskMessage.cs`**:
  - `QueueNames.TaskQueue`: hằng số `"demo.task.queue"`.
  - `TaskMessage`: `sealed record` gồm 4 thuộc tính: `TaskId` (`string`), `TaskName` (`string`), `Priority` (`int`), `CreatedAt` (`DateTimeOffset`).
- **`src/MessageSender/Program.cs`**: Đọc tham số dòng lệnh (`count`, `taskName`), kết nối RabbitMQ qua `ConnectionFactory`, khai báo queue bền vững và gửi từng `TaskMessage` dạng JSON với `MessageId` và `Persistent = true`.
- **`src/TaskProcessor/Program.cs`**: Cấu hình DI Container cho Worker Service, đăng ký `IConnection` singleton với cơ chế tự động khôi phục kết nối (`AutomaticRecoveryEnabled = true`) và đăng ký `QueueWorker` làm `HostedService`.
- **`src/TaskProcessor/QueueWorker.cs`**: Lớp xử lý chính kế thừa `BackgroundService`, thiết lập `BasicQosAsync` (`PrefetchCount`), đăng ký `AsyncEventingBasicConsumer`, giải mã JSON, xử lý công việc mô phỏng, và gọi `BasicAckAsync` / `BasicNackAsync`.
- **`src/TaskProcessor/appsettings.json`**: Chứa cấu hình mặc định:
  - `RabbitMQ:HostName`: `"localhost"`
  - `Worker:Name`: `"W1"`
  - `Worker:DelaySeconds`: `2`
  - `Worker:PrefetchCount`: `1`
- **Lưu ý về mã nguồn hiện có:** File `src/TaskProcessor/Worker.cs` là file mẫu sinh ra khi tạo project từ template Worker Service, hiện không được đăng ký trong `Program.cs` (project sử dụng `QueueWorker`). Ngoài ra, `MessageSender/Program.cs` hiện chưa bọc `try/catch` quanh bước kết nối RabbitMQ nên sẽ báo lỗi kết nối trực tiếp nếu broker chưa chạy.

---

## Phần 4. Cài đặt và khởi chạy RabbitMQ

### Bước 1. Kiểm tra container hiện có

Trước khi tạo container mới, kiểm tra xem container `edusubmit-rabbitmq` đã tồn tại hoặc đang chạy hay chưa:

```powershell
docker ps -a --filter "name=edusubmit-rabbitmq"
```

- **Nếu container `edusubmit-rabbitmq` đã có trạng thái `Up`:** Không chạy thêm lệnh `docker run --name edusubmit-rabbitmq ...` để tránh lỗi xung đột tên container (`Conflict. The container name "/edusubmit-rabbitmq" is already in use`). Có thể sử dụng trực tiếp RabbitMQ đang chạy.
- **Nếu container `edusubmit-rabbitmq` đã tồn tại nhưng ở trạng thái `Exited`:** Khởi động lại bằng `docker start edusubmit-rabbitmq` (hoặc xóa container cũ bằng `docker rm edusubmit-rabbitmq` nếu cần tạo mới).

### Bước 2. Khởi chạy RabbitMQ bằng Docker

Khi chưa có container `edusubmit-rabbitmq`, chạy lệnh sau trong PowerShell (giữ cửa sổ PowerShell này mở vì dùng cờ `--rm`):

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Ý nghĩa các tham số:
- `--name edusubmit-rabbitmq`: Đặt tên container là `edusubmit-rabbitmq`.
- `--rm`: Tự động xóa container khi dừng.
- `-p 5672:5672`: Mở cổng AMQP mặc định cho `MessageSender` và `TaskProcessor` kết nối.
- `-p 15672:15672`: Mở cổng giao diện web **RabbitMQ Management**.
- `rabbitmq:3-management`: Image RabbitMQ tích hợp sẵn plugin quản trị web.

### Bước 3. Truy cập RabbitMQ Management

1. Mở trình duyệt và truy cập: **`http://localhost:15672`**
2. Đăng nhập bằng tài khoản mặc định:
   - **Username:** `guest`
   - **Password:** `guest`
3. Chuyển sang tab **Queues and Streams** để theo dõi hàng đợi `demo.task.queue` trong quá trình chạy thực nghiệm.

---

## Phần 5. Khởi tạo và Build Solution

Mở PowerShell tại thư mục gốc của dự án `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo` và thực hiện khôi phục gói NuGet cùng build toàn bộ solution:

```powershell
cd "C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo"
dotnet restore
dotnet build TaskQueueDemo.slnx
```

### Kết quả mong đợi

Khi các gói phụ thuộc (`RabbitMQ.Client` 7.2.2, `Microsoft.Extensions.Hosting` 10.0.14) đã được khôi phục đầy đủ và mã nguồn hợp lệ, màn hình sẽ hiển thị kết quả biên dịch cho cả 3 project (`Messaging.Contracts`, `MessageSender`, `TaskProcessor`) tương ứng với:

```text
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

*(Ghi chú: Đã kiểm tra build trực tiếp trên máy với .NET SDK `10.0.403`, cả 3 project biên dịch thành công với 0 Warning và 0 Error. Nếu đã restore trước đó và cần build offline, có thể dùng `dotnet build TaskQueueDemo.slnx --no-restore`.)*

### Cách kiểm tra và xử lý lỗi thường gặp khi Build

- **Lỗi `dotnet` không nhận diện được hoặc thiếu SDK .NET 10:** Kiểm tra phiên bản SDK bằng `dotnet --info` (yêu cầu có `.NET SDK 10.x` vì cả 3 `.csproj` đặt `<TargetFramework>net10.0</TargetFramework>`).
- **Lỗi khi chạy `dotnet restore`:** Kiểm tra kết nối Internet để tải package từ NuGet (`nuget.org`), hoặc kiểm tra cấu hình proxy/NuGet source (`dotnet nuget list source`).
- **Lỗi `MSB1009: Project file does not exist`:** Đảm bảo đang đứng đúng thư mục `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo` có chứa file `TaskQueueDemo.slnx`.
- **Lỗi khóa file `.dll`/`.exe` khi build lại:** Kiểm tra xem cửa sổ PowerShell chạy `TaskProcessor` có đang mở hay không; nếu có, nhấn `Ctrl + C` để dừng worker trước khi build lại.

---

## Phần 6. Chức năng MessageSender

Project `MessageSender` (`src/MessageSender/Program.cs`) chịu trách nhiệm tạo và gửi các thông điệp công việc vào RabbitMQ.

### Cơ chế hoạt động trong mã nguồn

1. **Đọc tham số dòng lệnh:**
   - Tham số đầu tiên (`args[0]`): số lượng thông điệp cần gửi (`count`), mặc định là `5` nếu không truyền hoặc parse thất bại.
   - Các tham số tiếp theo (`args.Skip(1)`): ghép thành tên công việc (`taskName`), mặc định là `"Cham bai"`.
2. **Kết nối RabbitMQ:**
   - Đọc biến môi trường `RabbitMQ__HostName`; nếu không có thì dùng `"localhost"`.
   - Khởi tạo `ConnectionFactory` với `HostName = hostName`.
   - Mở kết nối bất đồng bộ với tên client `"MessageSender"` qua `await factory.CreateConnectionAsync("MessageSender")` và mở kênh qua `await connection.CreateChannelAsync()`.
3. **Khai báo Queue:**
   - Gọi `await channel.QueueDeclareAsync(...)` cho queue `QueueNames.TaskQueue` (`"demo.task.queue"`) với:
     - `durable: true` (queue tồn tại bền vững qua các lần restart broker),
     - `exclusive: false` (cho phép nhiều kết nối cùng truy cập),
     - `autoDelete: false` (không tự xóa khi hết consumer),
     - `arguments: null`.
4. **Tạo `TaskMessage` và chuyển dữ liệu thành JSON:**
   - Lặp `i` từ `1` đến `count`, tạo đối tượng:
     - `TaskId`: `$"TASK-{i:0000}"` (ví dụ `TASK-0001`, `TASK-0002`, ...)
     - `TaskName`: `$"{taskName} {i}"` (ví dụ `Cham bai 1`, `Cham bai 2`, ...)
     - `Priority`: `1`
     - `CreatedAt`: `DateTimeOffset.UtcNow`
   - Tuần tự hóa thành chuỗi JSON bằng `JsonSerializer.Serialize(message)` rồi chuyển thành mảng byte UTF-8 (`Encoding.UTF8.GetBytes(...)`).
5. **Thiết lập `MessageId`, `Persistent` và Publish thông điệp:**
   - Khởi tạo `BasicProperties` với:
     - `ContentType = "application/json"`
     - `MessageId = message.TaskId` (gắn mã định danh thông điệp để theo dõi/đối chiếu)
     - `Persistent = true` (yêu cầu RabbitMQ ghi thông điệp xuống đĩa khi queue là `durable: true`, giúp hạn chế mất dữ liệu nếu broker khởi động lại)
   - Gửi thông điệp qua `await channel.BasicPublishAsync(...)` với `exchange: string.Empty` (default exchange), `routingKey: QueueNames.TaskQueue` (`"demo.task.queue"`), `mandatory: false`.

### Lệnh chạy ví dụ

Từ thư mục `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo`, chạy lệnh:

```powershell
dotnet run --project src/MessageSender -- 5 "Cham bai"
```

Hoặc có thể chạy với tham số khác (ví dụ gửi 10 công việc):

```powershell
dotnet run --project src/MessageSender -- 10 "Cham bai tap"
```

*(Nếu chạy `dotnet run --project src/MessageSender` không truyền tham số sau `--`, chương trình tự dùng mặc định `5` công việc với tên `"Cham bai"`.)*

---

## Phần 7. Chức năng TaskProcessor

Project `TaskProcessor` là một **Worker Service** (`src/TaskProcessor/Program.cs` và `src/TaskProcessor/QueueWorker.cs`) liên tục lắng nghe và xử lý công việc từ hàng đợi `demo.task.queue`.

### Chi tiết cài đặt trong mã nguồn

1. **Worker Service & Dependency Injection (`Program.cs`):**
   - Khởi tạo host bằng `Host.CreateApplicationBuilder(args)`.
   - Đăng ký `QueueWorker` chạy nền thông qua `builder.Services.AddHostedService<QueueWorker>()`.
2. **Kết nối RabbitMQ (`Program.cs`):**
   - Đăng ký `IConnection` dạng Singleton từ `ConnectionFactory`:
     - `HostName`: đọc từ cấu hình `RabbitMQ:HostName` (mặc định `"localhost"`).
     - `AutomaticRecoveryEnabled = true` và `NetworkRecoveryInterval = TimeSpan.FromSeconds(10)` để tự động khôi phục kết nối nếu mạng hoặc broker tạm gián đoạn.
3. **Khai báo Queue & Cấu hình `PrefetchCount` (`QueueWorker.cs`):**
   - Trong `ExecuteAsync`, tạo channel bất đồng bộ (`await _connection.CreateChannelAsync()`) và khai báo lại queue `demo.task.queue` (`durable: true`, `exclusive: false`, `autoDelete: false`) để đảm bảo queue luôn tồn tại trước khi consume.
   - Đọc `Worker:PrefetchCount` từ `appsettings.json` (mặc định `1`) và gọi:
     ```csharp
     await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: prefetchCount, global: false);
     ```
     Điều này giới hạn mỗi consumer chỉ nhận tối đa 1 thông điệp chưa được ACK tại một thời điểm, giúp tránh quá tải bộ nhớ và phân phối đều công việc nếu chạy nhiều Worker song song.
4. **Consumer & Nhận thông điệp:**
   - Khởi tạo `AsyncEventingBasicConsumer(channel)` và gán trình xử lý sự kiện `consumer.ReceivedAsync`.
   - Đăng ký lắng nghe bằng `await channel.BasicConsumeAsync(queue: QueueNames.TaskQueue, autoAck: false, consumer: consumer);` (tắt `autoAck` để kiểm soát xác nhận thủ công sau khi xử lý xong).
5. **Deserialize JSON:**
   - Đọc byte payload từ `ea.Body.Span` thành chuỗi UTF-8 và giải mã bằng `JsonSerializer.Deserialize<TaskMessage>(json)`. Nếu kết quả `null` hoặc sai định dạng JSON thì ném `JsonException`.
6. **Xử lý công việc & Logging:**
   - Đọc `Worker:Name` (mặc định `"W1"`) và `Worker:DelaySeconds` (mặc định `2`).
   - Ghi log khi bắt đầu nhận: `[{Worker}] Nhan {TaskId}: {TaskName}`.
   - Mô phỏng thời gian xử lý bằng `await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken)`.
   - Ghi log khi hoàn tất: `[{Worker}] Xong {TaskId} -> ACK`.
   - Khi khởi động xong consumer, ghi log: `Worker dang cho thong diep tu RabbitMQ...`.
7. **Xử lý ACK và NACK:**
   - **Xử lý thành công:** Gọi `await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);` để RabbitMQ xóa thông điệp khỏi queue.
   - **Thông điệp hỏng / JSON không hợp lệ (`JsonException`):** Ghi log lỗi `"Thong diep hong, tu choi."` và gọi `await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);` để loại bỏ thông điệp lỗi khỏi hàng đợi, tránh lặp vô hạn.
   - **Lỗi ngoại lệ khác khi xử lý (`Exception`):** Ghi log `"Loi xu ly {TaskId}, se thu lai"` và gọi `await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);` để trả thông điệp về queue cho lần xử lý tiếp theo.
8. **Xử lý khi Worker bị dừng:**
   - Khi người dùng nhấn `Ctrl + C` hoặc host yêu cầu dừng (`stoppingToken.IsCancellationRequested`), `Task.Delay(..., stoppingToken)` ném `OperationCanceledException`.
   - Khối `catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)` chủ động không gửi ACK; khi channel/connection đóng lại, RabbitMQ tự động chuyển các thông điệp đang ở trạng thái *Unacked* quay về *Ready* trong hàng đợi để không bị mất công việc.

### Lệnh chạy Worker

Từ thư mục `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo`:

```powershell
dotnet run --project src/TaskProcessor
```

*(Tùy chọn minh họa cân bằng tải với `PrefetchCount = 1`: có thể mở thêm cửa sổ PowerShell thứ hai và chạy `dotnet run --project src/TaskProcessor -- --Worker:Name=W2` để quan sát hai worker `W1` và `W2` luân phiên nhận việc.)*

### Tóm tắt cơ chế ACK / NACK và Prefetch

| Cơ chế | Cấu hình / Lệnh trong `QueueWorker.cs` | Ý nghĩa thực tế |
| :--- | :--- | :--- |
| **Prefetch (`BasicQosAsync`)** | `prefetchSize: 0, prefetchCount: 1, global: false` | Mỗi Worker chỉ giữ tối đa 1 thông điệp *Unacked* tại một thời điểm, giúp chia đều tải khi có nhiều Worker và tránh tràn bộ nhớ |
| **ACK (`BasicAckAsync`)** | `ea.DeliveryTag, multiple: false` | Xác nhận xử lý thành công để RabbitMQ xóa thông điệp khỏi `demo.task.queue` |
| **NACK loại bỏ (`requeue: false`)** | `catch (JsonException)` → `requeue: false` | Từ chối thông điệp JSON hỏng/rỗng và không đưa lại queue, tránh lặp lỗi vô hạn |
| **NACK thử lại (`requeue: true`)** | `catch (Exception)` → `requeue: true` | Trả thông điệp về queue khi gặp lỗi tạm thời để Worker khác hoặc lần chạy sau xử lý lại |
| **Dừng Worker (`Cancellation`)** | `catch (OperationCanceledException)` không gửi ACK | Giữ thông điệp ở trạng thái chưa ACK để RabbitMQ tự đưa về `Ready` khi channel đóng |

---

## Phần 8. Quy trình hoạt động

Luồng xử lý tổng quát của hệ thống:

**`MessageSender` → `RabbitMQ Queue (demo.task.queue)` → `TaskProcessor Consumer` → `Xử lý công việc` → `ACK / NACK`**

1. `MessageSender` kết nối tới RabbitMQ (`localhost:5672`), đảm bảo hàng đợi `demo.task.queue` tồn tại, chuyển từng `TaskMessage` thành JSON và publish kèm `MessageId` + `Persistent = true`.
2. RabbitMQ lưu trữ các thông điệp vào `demo.task.queue` ở trạng thái **Ready** cho đến khi có Consumer nhận xử lý.
3. `TaskProcessor` (`QueueWorker`) kết nối RabbitMQ, thiết lập `BasicQosAsync` (`PrefetchCount = 1`), nhận thông điệp qua `AsyncEventingBasicConsumer` với `autoAck: false`.
4. Trong thời gian `QueueWorker` đang xử lý, thông điệp chuyển sang trạng thái **Unacked** trên RabbitMQ Management.
5. Kết thúc xử lý:
   - Nếu thành công: Worker gửi **ACK** (`BasicAckAsync`), RabbitMQ xóa thông điệp khỏi hàng đợi.
   - Nếu JSON hỏng: Worker gửi **NACK (`requeue: false`)**, RabbitMQ từ chối và loại thông điệp khỏi hàng đợi.
   - Nếu lỗi tạm thời: Worker gửi **NACK (`requeue: true`)**, RabbitMQ đưa thông điệp trở lại hàng đợi để thử lại.
   - Nếu Worker bị dừng giữa chừng: chưa có ACK nên RabbitMQ tự đưa thông điệp chưa ACK trở lại trạng thái **Ready**.

```mermaid
flowchart LR
    A["MessageSender (Producer)"] --> B["RabbitMQ Broker"]
    B --> C["demo.task.queue (Durable)"]
    C --> D["TaskProcessor (QueueWorker)"]
    D --> E["Deserialize JSON & Xử lý công việc"]
    E -->|Thành công| F["BasicAckAsync (ACK - Xóa khỏi queue)"]
    E -->|JSON hỏng| G["BasicNackAsync (NACK, requeue: false)"]
    E -->|Lỗi xử lý| H["BasicNackAsync (NACK, requeue: true)"]
    E -->|Worker dừng giữa chừng| I["Chưa ACK -> RabbitMQ trả lại queue"]
```

---

## Phần 9. Kết quả thực nghiệm

### Trạng thái kiểm chứng hiện tại

- **Đã kiểm chứng qua biên dịch và ảnh chụp thực nghiệm thực tế (`13/13` ảnh minh chứng):**
  - **Build Solution:** Đã biên dịch thành công toàn bộ solution `TaskQueueDemo.slnx` (`Messaging.Contracts`, `MessageSender`, `TaskProcessor`) trên `.NET 10` (`Build succeeded`, `0 Warning(s)`, `0 Error(s)` — minh chứng tại `screenshots/04-build-success.png` và kiểm tra trực tiếp bằng `dotnet build`).
  - **RabbitMQ trên Docker:** Container `edusubmit-rabbitmq` (`rabbitmq:3-management`, RabbitMQ `3.13.7`, Erlang `26.2.5.16`) đã khởi chạy với các cổng `5672` và `15672` (`screenshots/01-rabbitmq-running.png`).
  - **Gửi thông điệp (`MessageSender`):** Đã chạy `dotnet run --project src/MessageSender -- 5` và `dotnet run --project src/MessageSender -- 5 "Cham bai"`, kết nối tới `localhost` và gửi đủ 5 thông điệp `TASK-0001`..`TASK-0005` (`Cham bai 1`..`5`, kích thước `106`–`107 byte`) vào hàng đợi `demo.task.queue` (`screenshots/05-message-sender.png`, `screenshots/11-worker-completed.png`).
  - **Trạng thái Queue khi có thông điệp:** Trên RabbitMQ Management (`Queues and Streams`), hàng đợi `demo.task.queue` được tạo với loại `classic`, cờ `D` (Durable), trạng thái `running`; ảnh chụp trong lúc Consumer đang xử lý cho thấy `Ready: 2`, `Unacked: 1`, `Total: 3` (`screenshots/06-queue-ready.png`).
  - **Worker xử lý và gửi ACK:** `TaskProcessor` (`QueueWorker`) kết nối và chờ thông điệp (`Worker dang cho thong diep tu RabbitMQ...`), nhận từng công việc và phản hồi ACK (ảnh `screenshots/11-worker-completed.png` ghi nhận log `[W1] Nhan TASK-0002: Cham bai 2` → `[W1] Xong TASK-0002 -> ACK` và `[W1] Nhan TASK-0004: Cham bai 4` → `[W1] Xong TASK-0004 -> ACK`).
  - **Trạng thái Queue sau khi xử lý hết:** Sau khi Worker xử lý hoàn tất toàn bộ thông điệp, hàng đợi `demo.task.queue` trên RabbitMQ Management trở về trạng thái rỗng: `Ready: 0`, `Unacked: 0`, `Total: 0` (`screenshots/12-queue-empty.png`).
- **Lưu ý phạm vi kiểm chứng:** Các nhánh xử lý ngoại lệ trong `QueueWorker.cs` (gửi `BasicNackAsync` với `requeue: false` cho `JsonException` và `requeue: true` cho lỗi xử lý tạm thời, hoặc giữ nguyên chưa ACK khi dừng Worker bằng `Ctrl + C`) đã được kiểm tra ở mức mã nguồn (`screenshots/09.1-ack-nack.png`, `screenshots/09.2-ack-nack.png`), chưa có ảnh chụp riêng cho tình huống giả lập lỗi runtime.

### Hướng dẫn các bước kiểm tra thực nghiệm

1. **Kiểm tra RabbitMQ đang hoạt động:**
   - Chạy `docker ps --filter "name=edusubmit-rabbitmq"`, xác nhận cột `STATUS` là `Up` và cổng `0.0.0.0:5672->5672/tcp`, `0.0.0.0:15672->15672/tcp`.
   - Đăng nhập `http://localhost:15672` (`guest` / `guest`), trang **Overview** hiển thị trạng thái kết nối bình thường.
2. **Kiểm tra Queue được tạo:**
   - Sau khi chạy `MessageSender` (hoặc `TaskProcessor`), vào tab **Queues and Streams** trên RabbitMQ Management.
   - Kiểm tra xuất hiện hàng đợi tên **`demo.task.queue`**, cột **Features** có `D` (Durable), trạng thái `running`.
3. **Kiểm tra `MessageSender` gửi thành công (chưa bật `TaskProcessor`):**
   - Chạy `dotnet run --project src/MessageSender -- 5 "Cham bai"`.
   - Quan sát console in ra dòng kết nối `Da ket noi RabbitMQ tai localhost`, 5 dòng `Da gui TASK-0001` đến `TASK-0005` kèm dung lượng byte, và dòng tổng kết đưa 5 công việc vào `'demo.task.queue'`.
4. **Kiểm tra Queue xuất hiện số lượng `Ready` phù hợp:**
   - Trên tab **Queues and Streams** của RabbitMQ Management (khi chưa chạy `TaskProcessor`), quan sát hàng đợi `demo.task.queue` hiển thị **`Ready: 5`**, `Unacked: 0`, `Total: 5` (hoặc khi Worker đang chạy sẽ thấy `Unacked: 1` và `Ready` giảm dần).
5. **Kiểm tra Worker nhận và xử lý thông điệp:**
   - Chạy `dotnet run --project src/TaskProcessor`.
   - Quan sát console in `Worker dang cho thong diep tu RabbitMQ...`, sau đó lần lượt nhận từng công việc (`[W1] Nhan TASK-0001: Cham bai 1`, ...), mỗi công việc mất khoảng `2` giây (`Worker:DelaySeconds = 2`).
6. **Kiểm tra ACK sau khi xử lý thành công:**
   - Quan sát sau mỗi 2 giây log hiển thị `[W1] Xong TASK-0001 -> ACK` ... `[W1] Xong TASK-0005 -> ACK`.
   - Số lượng thông điệp `Ready` trên giao diện quản trị giảm dần theo từng ACK.
7. **Kiểm tra Queue trở về trạng thái rỗng khi đã xử lý hết:**
   - Sau khi Worker hoàn tất toàn bộ thông điệp, kiểm tra lại tab **Queues and Streams** trên RabbitMQ Management: `demo.task.queue` có **`Ready: 0`**, **`Unacked: 0`**, **`Total: 0`**.

### Bảng ghi nhận kết quả thực nghiệm

| STT | Hạng mục kiểm tra | Kết quả quan sát thực tế | Minh chứng |
| :-: | :--- | :--- | :--- |
| 1 | Build Solution (`dotnet build TaskQueueDemo.slnx`) | `Build succeeded`, `0 Warning(s)`, `0 Error(s)` | `screenshots/04-build-success.png` |
| 2 | Khởi chạy RabbitMQ Docker (`edusubmit-rabbitmq`) | Container khởi chạy thành công; Management UI chạy RabbitMQ `3.13.7` | `screenshots/01-rabbitmq-running.png` |
| 3 | Chạy `MessageSender` gửi 5 tác vụ | Kết nối `localhost`, gửi đủ `TASK-0001`..`TASK-0005` (`106`–`107 byte`) | `screenshots/05-message-sender.png` |
| 4 | Queue `demo.task.queue` trên Management UI | Loại `classic`, Features `D`, `running` (`Ready: 2`, `Unacked: 1`, `Total: 3` lúc đang xử lý) | `screenshots/06-queue-ready.png` |
| 5 | Chạy `TaskProcessor` nhận và xử lý | Consumer lắng nghe và xử lý kèm ACK (`[W1] Nhan ...` → `[W1] Xong ... -> ACK`) | `screenshots/11-worker-completed.png` |
| 6 | Queue sau khi xử lý hết | `Ready: 0`, `Unacked: 0`, `Total: 0` | `screenshots/12-queue-empty.png` |

---

## Phần 10. Hình ảnh minh chứng

Tất cả **13 ảnh chụp màn hình** (trong đó mục `09` được chia thành `09.1` và `09.2`) được lưu trong thư mục **`screenshots/`** tại `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\`.

Liệt kê các file hiện có trong thư mục `screenshots`:

```powershell
Get-ChildItem .\screenshots
```

Kiểm tra nhanh danh sách ảnh đã có và ảnh còn thiếu:

```powershell
.\CaptureEvidence.ps1
```

### Hướng dẫn chung để chụp ảnh bằng `Windows + Shift + S`

1. Mở cửa sổ cần chụp (PowerShell, VS Code hoặc trình duyệt tại `http://localhost:15672`), phóng to đủ nhìn rõ nội dung.
2. Nhấn tổ hợp phím **`Windows + Shift + S`** để bật công cụ cắt màn hình (**Snipping Tool**).
3. Kéo chọn vùng màn hình chứa đầy đủ thông tin cần minh chứng.
4. Nhấn vào thông báo ảnh vừa chụp (hoặc mở Snipping Tool), nhấn `Ctrl + S`, chọn định dạng **PNG (`.png`)** và lưu đúng tên file vào thư mục `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\`.

### Danh sách kiểm tra 13 ảnh minh chứng

| STT | Tên file | Nội dung chính | Trạng thái hiện tại |
| :-: | :--- | :--- | :--- |
| 01 | `01-rabbitmq-running.png` | RabbitMQ chạy trên Docker (`edusubmit-rabbitmq`) | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 02 | `02-solution-structure.png` | Khởi tạo Solution gồm 3 project | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 03 | `03-task-message.png` | Nội dung `TaskMessage.cs` | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 04 | `04-build-success.png` | Kết quả Build thành công | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 05 | `05-message-sender.png` | `MessageSender` gửi thông điệp | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 06 | `06-queue-ready.png` | Queue `demo.task.queue` đang chứa thông điệp (`Ready` / `Unacked`) | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 07 | `07-worker-service.png` | Mã nguồn cấu hình Worker Service (`Program.cs`) | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 08 | `08-consumer-running.png` | Mã nguồn `QueueWorker` và luồng Consumer | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 09.1 | `09.1-ack-nack.png` | Mã nguồn xử lý NACK khi JSON lỗi (`JsonException`) | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 09.2 | `09.2-ack-nack.png` | Mã nguồn xử lý công việc và gửi ACK (`BasicAckAsync`) | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 10 | `10-prefetch.png` | Cấu hình `PrefetchCount` (`BasicQosAsync`) | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 11 | `11-worker-completed.png` | Worker nhận và hoàn tất xử lý công việc (`ACK`) | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |
| 12 | `12-queue-empty.png` | Queue đã xử lý hết thông điệp (`Ready = 0`) | `[ĐÃ CÓ ẢNH MINH CHỨNG]` |

---

### Chi tiết từng ảnh minh chứng

#### 1. `01-rabbitmq-running.png` – RabbitMQ chạy trên Docker
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** PowerShell (lệnh khởi chạy container `edusubmit-rabbitmq`).
- **Nội dung cần chụp:** Hiển thị lệnh `docker run -d --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management`, quá trình pull image và container ID khởi chạy thành công.
- **Cách chụp (`Windows + Shift + S`):** Chạy lệnh Docker trong PowerShell, nhấn `Windows + Shift + S` khoanh vùng terminal hiển thị tên container và mã container, sau đó lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\01-rabbitmq-running.png`

![RabbitMQ Running](screenshots/01-rabbitmq-running.png)
*Hình 1: Container RabbitMQ `edusubmit-rabbitmq` được khởi chạy trên Docker.*

---

#### 2. `02-solution-structure.png` – Cấu trúc Solution gồm 3 project
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** PowerShell (hoặc VS Code Explorer).
- **Nội dung cần chụp:** Hiển thị rõ quá trình khởi tạo `TaskQueueDemo.slnx` và 3 project: `src/Messaging.Contracts`, `src/MessageSender`, `src/TaskProcessor`.
- **Cách chụp (`Windows + Shift + S`):** Mở PowerShell hoặc cây thư mục `src/` trong VS Code, nhấn `Windows + Shift + S` chụp rõ cấu trúc 3 project và lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\02-solution-structure.png`

![Solution Structure](screenshots/02-solution-structure.png)
*Hình 2: Khởi tạo solution `TaskQueueDemo.slnx` gồm 3 project.*

---

#### 3. `03-task-message.png` – Nội dung `TaskMessage.cs`
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** VS Code (trình soạn thảo mã nguồn).
- **Nội dung cần chụp:** Hiển thị toàn bộ file `src/Messaging.Contracts/TaskMessage.cs` với `QueueNames.TaskQueue = "demo.task.queue"` và `public sealed record TaskMessage(...)`.
- **Cách chụp (`Windows + Shift + S`):** Mở `src/Messaging.Contracts/TaskMessage.cs`, nhấn `Windows + Shift + S` chụp phần code và tên tab file, sau đó lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\03-task-message.png`

![TaskMessage Contract](screenshots/03-task-message.png)
*Hình 3: Định nghĩa `QueueNames` và hợp đồng dữ liệu `TaskMessage` trong `Messaging.Contracts`.*

---

#### 4. `04-build-success.png` – Kết quả Build thành công
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** PowerShell tại thư mục `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo`.
- **Nội dung cần chụp:** Hiển thị lệnh `dotnet build TaskQueueDemo.slnx` cùng kết quả `Restore complete` và `Build succeeded` cho `Messaging.Contracts`, `MessageSender`, `TaskProcessor`.
- **Cách chụp (`Windows + Shift + S`):** Chạy lệnh build trong PowerShell, nhấn `Windows + Shift + S` chụp cửa sổ terminal chứa đủ lệnh và kết quả thành công, sau đó lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\04-build-success.png`

![Build Success](screenshots/04-build-success.png)
*Hình 4: Kết quả biên dịch thành công toàn bộ solution `TaskQueueDemo.slnx`.*

---

#### 5. `05-message-sender.png` – `MessageSender` gửi thông điệp
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** PowerShell tại thư mục `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo`.
- **Nội dung cần chụp:** Hiển thị lệnh `dotnet run --project src/MessageSender -- 5` cùng log từ `Da ket noi RabbitMQ tai localhost` đến `Xong. Da dua 5 cong viec vao 'demo.task.queue' tai localhost.`.
- **Cách chụp (`Windows + Shift + S`):** Chạy `MessageSender`, nhấn `Windows + Shift + S` chụp cửa sổ PowerShell và lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\05-message-sender.png`

![MessageSender Output](screenshots/05-message-sender.png)
*Hình 5: `MessageSender` kết nối RabbitMQ và gửi 5 thông điệp công việc vào hàng đợi.*

---

#### 6. `06-queue-ready.png` – Queue có thông điệp `Ready`
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** RabbitMQ Management tại `http://localhost:15672` → tab **Queues and Streams**.
- **Nội dung cần chụp:** Hàng đợi `demo.task.queue` hiển thị trạng thái `running`, `Features` là `D` và các cột `Ready`, `Unacked`, `Total` thể hiện thông điệp đang nằm trên hàng đợi (`Ready: 2`, `Unacked: 1`, `Total: 3`).
- **Cách chụp (`Windows + Shift + S`):** Mở tab **Queues and Streams** khi đang có thông điệp trong queue, nhấn `Windows + Shift + S` chụp bảng hàng đợi và lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\06-queue-ready.png`

![Queue Ready Messages](screenshots/06-queue-ready.png)
*Hình 6: Hàng đợi `demo.task.queue` trên RabbitMQ Management khi có thông điệp `Ready` và `Unacked`.*

---

#### 7. `07-worker-service.png` – Mã nguồn Worker Service
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** VS Code (trình soạn thảo mã nguồn).
- **Nội dung cần chụp:** Hiển thị phần tạo `Host.CreateApplicationBuilder`, đăng ký `AddSingleton<IConnection>` với `AutomaticRecoveryEnabled = true` trong `src/TaskProcessor/Program.cs`.
- **Cách chụp (`Windows + Shift + S`):** Mở `src/TaskProcessor/Program.cs` trong VS Code, nhấn `Windows + Shift + S` chụp rõ code và lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\07-worker-service.png`

![Worker Service Code](screenshots/07-worker-service.png)
*Hình 7: Cấu hình kết nối RabbitMQ và Worker Service trong `src/TaskProcessor/Program.cs`.*

---

#### 8. `08-consumer-running.png` – Consumer nhận thông điệp
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** VS Code (file `src/TaskProcessor/QueueWorker.cs` kèm terminal bên dưới).
- **Nội dung cần chụp:** Hiển thị phần khai báo `public sealed class QueueWorker : BackgroundService` cùng dependency injection (`ILogger<QueueWorker>`, `IConnection`, `IConfiguration`) và luồng chạy trong terminal.
- **Cách chụp (`Windows + Shift + S`):** Mở `src/TaskProcessor/QueueWorker.cs` và terminal chạy ứng dụng, nhấn `Windows + Shift + S` chụp rõ code và terminal, sau đó lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\08-consumer-running.png`

![Consumer Running](screenshots/08-consumer-running.png)
*Hình 8: Lớp `QueueWorker` kế thừa `BackgroundService` và tiến trình gửi/nhận thông điệp.*

---

#### 9.1. `09.1-ack-nack.png` – Mã nguồn xử lý NACK (`JsonException`)
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** VS Code (file `src/TaskProcessor/QueueWorker.cs`, dòng 69–88).
- **Nội dung cần chụp:** Hiển thị khối `catch (JsonException ex)` ghi log `"Thong diep hong, tu choi."` và gọi `await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);` để loại bỏ thông điệp JSON lỗi.
- **Cách chụp (`Windows + Shift + S`):** Cuộn `QueueWorker.cs` tới dòng 69–88, nhấn `Windows + Shift + S` chụp rõ đoạn mã và lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\09.1-ack-nack.png`

![NACK Handling](screenshots/09.1-ack-nack.png)
*Hình 9.1: Xử lý từ chối thông điệp JSON lỗi bằng `BasicNackAsync(..., requeue: false)` trong `QueueWorker.cs`.*

---

#### 9.2. `09.2-ack-nack.png` – Mã nguồn xử lý công việc và gửi ACK
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** VS Code (file `src/TaskProcessor/QueueWorker.cs`, dòng 95–114).
- **Nội dung cần chụp:** Hiển thị `await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken);`, lệnh `await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);` và log `"[{Worker}] Xong {TaskId} -> ACK"`.
- **Cách chụp (`Windows + Shift + S`):** Cuộn `QueueWorker.cs` tới đoạn xử lý và xác nhận ACK, nhấn `Windows + Shift + S` chụp rõ đoạn mã và lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\09.2-ack-nack.png`

![ACK Handling](screenshots/09.2-ack-nack.png)
*Hình 9.2: Xác nhận hoàn tất công việc bằng `BasicAckAsync` trong `QueueWorker.cs`.*

---

#### 10. `10-prefetch.png` – Cấu hình `PrefetchCount`
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** VS Code (file `src/TaskProcessor/QueueWorker.cs`, dòng 41–50).
- **Nội dung cần chụp:** Hiển thị đọc giá trị `_configuration.GetValue<ushort>("Worker:PrefetchCount", 1)` và gọi `await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: prefetchCount, global: false);`.
- **Cách chụp (`Windows + Shift + S`):** Cuộn `QueueWorker.cs` tới đoạn cấu hình `BasicQosAsync`, nhấn `Windows + Shift + S` chụp rõ đoạn code và lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\10-prefetch.png`

![PrefetchCount Configuration](screenshots/10-prefetch.png)
*Hình 10: Giới hạn số thông điệp chưa xử lý qua `PrefetchCount` và `BasicQosAsync`.*

---

#### 11. `11-worker-completed.png` – Worker xử lý công việc
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** PowerShell chia 2 cửa sổ song song (`TaskProcessor` bên trái, `MessageSender` bên phải).
- **Nội dung cần chụp:** Cửa sổ phải chạy `dotnet run --project src/MessageSender -- 5 "Cham bai"` gửi đủ `TASK-0001`..`TASK-0005`; cửa sổ trái chạy `dotnet run --project src/TaskProcessor` hiển thị `Worker dang cho thong diep tu RabbitMQ...` và log nhận/hoàn tất kèm `ACK` (`[W1] Nhan TASK-0002` → `[W1] Xong TASK-0002 -> ACK`, `[W1] Nhan TASK-0004` → `[W1] Xong TASK-0004 -> ACK`).
- **Cách chụp (`Windows + Shift + S`):** Mở 2 terminal cạnh nhau chạy `TaskProcessor` và `MessageSender`, nhấn `Windows + Shift + S` chụp toàn bộ kết quả và lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\11-worker-completed.png`

![Worker Completed Tasks](screenshots/11-worker-completed.png)
*Hình 11: `MessageSender` gửi việc và `TaskProcessor` xử lý kèm xác nhận `ACK`.*

---

#### 12. `12-queue-empty.png` – Queue đã xử lý hết thông điệp
- **Trạng thái:** `[ĐÃ CÓ ẢNH MINH CHỨNG]`
- **Vị trí cần chụp:** RabbitMQ Management tại `http://localhost:15672` → tab **Queues and Streams**.
- **Nội dung cần chụp:** Hàng đợi `demo.task.queue` hiển thị **`Ready: 0`**, **`Unacked: 0`**, **`Total: 0`** sau khi Worker xử lý xong toàn bộ thông điệp.
- **Cách chụp (`Windows + Shift + S`):** Quay lại tab **Queues and Streams** trên trình duyệt sau khi Worker hoàn thành, nhấn `Windows + Shift + S` chụp bảng trạng thái hàng đợi và lưu PNG.
- **Đường dẫn lưu chính xác:** `C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo\screenshots\12-queue-empty.png`

![Queue Empty](screenshots/12-queue-empty.png)
*Hình 12: Hàng đợi `demo.task.queue` trở về trạng thái rỗng (`Ready: 0`, `Unacked: 0`) sau khi xử lý hết.*

---

## Phần 11. Kết luận

Qua bài thực hành **Bài 6 – RabbitMQ và Worker Service (`TaskQueueDemo`)**, hệ thống xử lý công việc bất đồng bộ đã được xây dựng và kiểm chứng hoạt động hoàn chỉnh trên nền tảng **.NET 10**, **RabbitMQ.Client 7.2.2** và **Docker**:

- Tách biệt rõ ràng các thành phần theo 3 project: `Messaging.Contracts` (hợp đồng dữ liệu `TaskMessage` và tên hàng đợi `demo.task.queue`), `MessageSender` (Producer gửi thông điệp JSON kèm `MessageId` và `Persistent = true`) và `TaskProcessor` (Worker Service `QueueWorker : BackgroundService`).
- Áp dụng đúng các cơ chế đảm bảo độ tin cậy thông điệp: khai báo hàng đợi bền vững (`durable: true`), giới hạn lượng công việc chưa xác nhận bằng `PrefetchCount` (`BasicQosAsync`), tắt xác nhận tự động (`autoAck: false`), sử dụng `BasicAckAsync` khi hoàn tất, `BasicNackAsync(..., requeue: false)` khi dữ liệu JSON hỏng, `BasicNackAsync(..., requeue: true)` khi gặp lỗi tạm thời, và bảo toàn thông điệp chưa ACK khi Worker dừng đột ngột.
- Kết quả build solution đạt `0 Warning(s)`, `0 Error(s)` và toàn bộ `13/13` ảnh minh chứng thực nghiệm từ khởi chạy Docker RabbitMQ, gửi 5 thông điệp, theo dõi trạng thái queue trên RabbitMQ Management đến xử lý ACK hoàn tất đều đã được kiểm chứng đầy đủ.

**Hướng phát triển tiếp theo:** Có thể bổ sung Dead-Letter Exchange (DLX) cho các thông điệp bị từ chối với `requeue: false`, cấu hình tài khoản/biến môi trường bảo mật hơn cho môi trường triển khai thật, và viết kịch bản kiểm thử tự động cho các nhánh xử lý `NACK`.
