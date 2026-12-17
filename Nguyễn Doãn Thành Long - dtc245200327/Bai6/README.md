# BÀI 6: XỬ LÝ BẤT ĐỒNG BỘ VỚI HÀNG ĐỢI VÀ WORKER SERVICE

## 1. Thông tin sinh viên

- **Họ và tên:** Nguyễn Doãn Thành Long
- **Mã số sinh viên (MSSV):** `DTC245200327`
- **Lớp:** `CNTTK23E`
- **Môn học:** Phát triển ứng dụng phân tán
- **Ngày thực hiện:** 17/12/2026

---

## 2. Giới thiệu tổng quan

Bài thực hành số 6 áp dụng mô hình **xử lý bất đồng bộ qua hàng đợi (Message Queue)** và **dịch vụ xử lý nền (Worker Service)** với **RabbitMQ (`RabbitMQ.Client 7.2.2`)** trên nền **.NET 10**:

1. **Phần 2 – `TaskQueueDemo` (Đã hoàn thành):**
   - `Messaging.Contracts`: Thư viện hợp đồng dùng chung gồm hằng số tên hàng đợi `QueueNames.TaskQueue = "demo.task.queue"` và bản ghi `TaskMessage(TaskId, TaskName, Priority, CreatedAt)`.
   - `MessageSender`: Ứng dụng console đóng vai trò **Producer**, kết nối RabbitMQ qua `IConnection` / `IChannel`, khai báo hàng đợi bền vững (`durable: true`), tuần tự hóa thông điệp sang JSON UTF-8, gắn `ContentType`, `MessageId`, `Persistent = true` và đẩy vào hàng đợi không chặn (`BasicPublishAsync`), hỗ trợ tạo ca bình thường, ca lỗi tạm (`tam-thoi`), ca thông điệp hỏng (`hong`) và mức ưu tiên (`1..3` — Luyện tập PI 6.2).
   - `TaskProcessor`: Ứng dụng `.NET Worker Service` (`BackgroundService`) đóng vai trò **Consumer**, đăng ký `IConnection` dạng Singleton có tự phục hồi (`AutomaticRecoveryEnabled = true`), cấu hình phân phối công bằng `PrefetchCount = 1` (`BasicQosAsync`), tắt tự xác nhận (`autoAck: false`), xử lý đủ 3 nhánh `ack / nack` (`BasicAckAsync`, `BasicNackAsync(..., requeue: true)`, `BasicNackAsync(..., requeue: false)`), nhận cấu hình từ `appsettings.json` / biến môi trường / đối số dòng lệnh, và thống kê số việc hoàn thành cùng số lần `nack` khi dừng worker.
2. **Phần 3 – `AsyncQueueSubmissionSystem` (EduSubmit):** *(Sẽ triển khai và cập nhật tiếp ở bước sau).*

---

## 3. Cấu trúc thư mục `Bai6/` (Hiện tại – Phần 2)

```text
Bai6/
├── anh/                                 # Thư mục lưu ảnh chụp minh chứng
│   ├── 01-taskqueue-build.png
│   ├── 02-messagesender-gui5.png
│   ├── 03-rabbitmq-queues-ready5.png
│   ├── 04-worker-xuly-5viec.png
│   ├── 05-messagesender-tamthoi-hong.png
│   ├── 06-rabbitmq-queues-unacked1.png
│   └── 07-phathu-broker-tat.png
├── TaskQueueDemo/
│   ├── src/
│   │   ├── Messaging.Contracts/
│   │   │   ├── Messaging.Contracts.csproj
│   │   │   └── TaskMessage.cs
│   │   ├── MessageSender/
│   │   │   ├── MessageSender.csproj
│   │   │   └── Program.cs
│   │   └── TaskProcessor/
│   │       ├── Properties/
│   │       │   └── launchSettings.json
│   │       ├── appsettings.Development.json
│   │       ├── appsettings.json
│   │       ├── Program.cs
│   │       ├── QueueWorker.cs
│   │       └── TaskProcessor.csproj
│   ├── .gitignore
│   └── TaskQueueDemo.slnx
└── README.md
```

---

## 4. Hướng dẫn chạy & Kết quả kiểm thử Phần 2 (`TaskQueueDemo`)

### 4.1. Khởi động RabbitMQ (Docker – Cửa sổ 1)

```powershell
# Khởi chạy container RabbitMQ có giao diện quản trị (cổng 5672 AMQP, 15672 Web UI)
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

> *Lưu ý trên máy cục bộ:* Nếu máy đã có sẵn image `rabbitmq:3-management-alpine`, có thể thay tên image tương ứng; giao diện quản trị truy cập tại `http://localhost:15672` với tài khoản mặc định `guest` / `guest`.

### 4.2. Build giải pháp & chạy `MessageSender` khi chưa có Worker

```powershell
cd "Bai6/TaskQueueDemo"
dotnet build TaskQueueDemo.slnx

# Gửi 5 việc vào hàng đợi khi chưa bật TaskProcessor (Cửa sổ 2)
dotnet run --project src/MessageSender -- 5
```

**Kết quả chạy thật `MessageSender -- 5` (đã kiểm chứng với `edusubmit-rabbitmq`):**

```text
[09:46:04.943] Da gui TASK-0001: Cham bai 1 (107 byte)
[09:46:04.955] Da gui TASK-0002: Cham bai 2 (107 byte)
[09:46:04.955] Da gui TASK-0003: Cham bai 3 (107 byte)
[09:46:04.955] Da gui TASK-0004: Cham bai 4 (107 byte)
[09:46:04.955] Da gui TASK-0005: Cham bai 5 (107 byte)
Xong. Da dua 5 cong viec vao 'demo.task.queue' tai localhost. Khong cho ai xu ly!
```

Kiểm tra hàng đợi qua `rabbitmqctl`:

```text
name             messages_ready  messages_unacknowledged  durable
demo.task.queue  5               0                        true
```

### 4.3. Chạy hai Worker cạnh tranh (`W1`, `W2`) và kiểm thử `ack / nack` + Luyện tập PI 6.2

```powershell
# Cửa sổ 3 - Worker W1 (mặc định theo appsettings.json)
dotnet run --project src/TaskProcessor

# Cửa sổ 4 - Worker W2 (ghi đè tên bằng đối số dòng lệnh)
dotnet run --project src/TaskProcessor -- --Worker:Name=W2

# Cửa sổ 2 - Gửi lần lượt ca lỗi tạm, ca thông điệp hỏng và ca ưu tiên mức 3 (Luyện tập PI 6.2)
dotnet run --project src/MessageSender -- 1 tam-thoi
dotnet run --project src/MessageSender -- hong
dotnet run --project src/MessageSender -- 3 gap 3
```

**Log chạy thật khi `W1` và `W2` xử lý `5` việc tồn + `1 tam-thoi` + `hong` + `3 gap 3`:**

```text
# Terminal W1:
[09:49:56] info: TaskProcessor.QueueWorker[0] [W1] Dang lang nghe 'demo.task.queue' (Delay=2s, Prefetch=1). Nhan Ctrl+C de dung.
[09:49:56] info: TaskProcessor.QueueWorker[0] [W1] Nhan TASK-0001: Cham bai 1 (uu tien 1) -> dang xu ly 2s...
[09:49:58] info: TaskProcessor.QueueWorker[0] [W1] Xong TASK-0001 -> ack. Tong da xu ly: 1
[09:49:58] info: TaskProcessor.QueueWorker[0] [W1] Nhan TASK-0003: Cham bai 3 (uu tien 1) -> dang xu ly 2s...
[09:50:00] info: TaskProcessor.QueueWorker[0] [W1] Xong TASK-0003 -> ack. Tong da xu ly: 2
[09:50:00] info: TaskProcessor.QueueWorker[0] [W1] Nhan TASK-0005: Cham bai 5 (uu tien 1) -> dang xu ly 2s...
[09:50:02] info: TaskProcessor.QueueWorker[0] [W1] Xong TASK-0005 -> ack. Tong da xu ly: 3
[09:50:10] info: TaskProcessor.QueueWorker[0] [W1] Nhan TASK-0001: gap 1 (uu tien 3) -> dang xu ly 1s...
[09:50:11] info: TaskProcessor.QueueWorker[0] [W1] Xong TASK-0001 -> ack. Tong da xu ly: 4
[09:50:11] info: TaskProcessor.QueueWorker[0] [W1] Nhan TASK-0003: gap 3 (uu tien 3) -> dang xu ly 1s...
[09:50:12] info: TaskProcessor.QueueWorker[0] [W1] Xong TASK-0003 -> ack. Tong da xu ly: 5

# Terminal W2:
[09:49:56] info: TaskProcessor.QueueWorker[0] [W2] Dang lang nghe 'demo.task.queue' (Delay=2s, Prefetch=1). Nhan Ctrl+C de dung.
[09:49:56] info: TaskProcessor.QueueWorker[0] [W2] Nhan TASK-0002: Cham bai 2 (uu tien 1) -> dang xu ly 2s...
[09:49:58] info: TaskProcessor.QueueWorker[0] [W2] Xong TASK-0002 -> ack. Tong da xu ly: 1
[09:49:58] info: TaskProcessor.QueueWorker[0] [W2] Nhan TASK-0004: Cham bai 4 (uu tien 1) -> dang xu ly 2s...
[09:50:00] info: TaskProcessor.QueueWorker[0] [W2] Xong TASK-0004 -> ack. Tong da xu ly: 2
[09:50:02] warn: TaskProcessor.QueueWorker[0] [W2] TASK-0001 loi tam thoi -> nack, requeue=true (tra lai hang doi)
[09:50:02] info: TaskProcessor.QueueWorker[0] [W2] Nhan TASK-0001: tam-thoi 1 (uu tien 1) (GIAO LAI) -> dang xu ly 2s...
[09:50:04] info: TaskProcessor.QueueWorker[0] [W2] Xong TASK-0001 -> ack. Tong da xu ly: 3
[09:50:07] warn: TaskProcessor.QueueWorker[0] [W2] Thong diep hong, tu choi (nack, requeue=false): { day-khong-phai-json
[09:50:10] info: TaskProcessor.QueueWorker[0] [W2] Nhan TASK-0002: gap 2 (uu tien 3) -> dang xu ly 1s...
[09:50:11] info: TaskProcessor.QueueWorker[0] [W2] Xong TASK-0002 -> ack. Tong da xu ly: 4
```

Sau khi xử lý xong, hàng đợi `demo.task.queue` trở về `messages_ready = 0`, `messages_unacknowledged = 0`. Khi nhấn `Ctrl+C` dừng worker, `QueueWorker` ghi log tổng kết `[W1] Dung worker: <Done> viec xong, <Nack> lan nack`.

---

## 5. Minh chứng hình ảnh Phần 2 (`TaskQueueDemo`)

### 5.1. Bước 2 – Build giải pháp `TaskQueueDemo` (`01-taskqueue-build.png`)

![Build TaskQueueDemo thành công](anh/01-taskqueue-build.png)

- **Thấy gì:** Lệnh `dotnet build TaskQueueDemo.slnx` biên dịch sạch cả 3 dự án (`Messaging.Contracts`, `MessageSender`, `TaskProcessor`) trên `net10.0` (`Build succeeded in 9.2s`).

### 5.2. Bước 4 – Gửi 5 việc khi chưa có Worker (`02-messagesender-gui5.png` & `03-rabbitmq-queues-ready5.png`)

| Terminal `MessageSender -- 5` | Tab `Queues` tại `http://localhost:15672` |
|---|---|
| ![MessageSender gửi 5 việc](anh/02-messagesender-gui5.png) | ![Tab Queues hiển thị Ready = 5](anh/03-rabbitmq-queues-ready5.png) |

- **Thấy gì:** `MessageSender` gửi 5 bản ghi JSON (`TASK-0001..TASK-0005`, `107 byte`/tin) rồi thoát ngay; trên trang quản trị RabbitMQ tab `Queues and Streams`, hàng đợi `demo.task.queue` (`classic`) hiển thị `Features: D` (durable), `Ready = 5`, `Unacked = 0`, `Total = 5`.
- **Giải thích:** Hàng đợi đóng vai trò bộ đệm thời gian (**temporal decoupling**): bên gửi không cần chờ bên nhận đang chạy.

### 5.3. Bước 5–6 – Worker `TaskProcessor` xử lý 5 việc tồn (`04-worker-xuly-5viec.png`)

![Worker W1 nhận và xử lý 5 việc tồn](anh/04-worker-xuly-5viec.png)

- **Thấy gì:** Khi khởi động `dotnet run --project src/TaskProcessor`, worker `[W1]` kết nối tới `'demo.task.queue'` (`Delay=2s, Prefetch=1`), lấy tuần tự từng việc `TASK-0001..TASK-0005`, xử lý 2 giây rồi xác nhận `ack` (`Tong da xu ly: 5`).

### 5.4. Bước 7 – Gửi ca lỗi tạm `tam-thoi`, thông điệp `hong` & trạng thái `Unacked` (`05-messagesender-tamthoi-hong.png` & `06-rabbitmq-queues-unacked1.png`)

| Gửi `1 tam-thoi` và `hong` | Tab `Queues` khi thông điệp đang chờ xác nhận (`Unacked = 1`) |
|---|---|
| ![MessageSender gửi 1 tam-thoi và hong](anh/05-messagesender-tamthoi-hong.png) | ![Tab Queues hiển thị Unacked = 1](anh/06-rabbitmq-queues-unacked1.png) |

- **Thấy gì:** `MessageSender` gửi thêm ca `1 tam-thoi` (`107 byte`) và thông điệp hỏng cú pháp `{ day-khong-phai-json` (`21 byte`); trên tab `Queues and Streams`, khi worker đang cầm thông điệp mà chưa `BasicAckAsync` (`autoAck: false`), cột `Unacked` hiển thị `1` thay vì biến mất khỏi broker.

---

## 6. Giải thích kỹ thuật cốt lõi (Phần 2)

1. **`IConnection` vs `IChannel`:** `Connection` là kết nối TCP bền vững tới cổng `5672` (chi phí bắt tay đắt nên mở 1 lần dùng chung dạng Singleton); `Channel` là kênh logic đa hợp bên trong kết nối đó (mở nhẹ theo worker hoặc lượt gửi).
2. **`QueueDeclareAsync` có tính idempotent:** Cả Producer và Consumer đều khai báo hàng đợi giống nhau (`durable: true, exclusive: false, autoDelete: false`). Nhờ vậy không phụ thuộc bên nào khởi động trước, nhưng **cùng tên hàng đợi bắt buộc phải trùng tham số** nếu không broker sẽ từ chối bằng `406 PRECONDITION_FAILED`.
3. **Ba nhánh xử lý với `autoAck: false`:**
   - Đọc và xử lý thành công $\rightarrow$ `BasicAckAsync(ea.DeliveryTag, multiple: false)` *sau khi* hoàn tất công việc để xóa khỏi hàng đợi.
   - Thông điệp đúng định dạng nhưng gặp lỗi tạm $\rightarrow$ `BasicNackAsync(..., requeue: true)` trả về hàng đợi để giao lại (có cờ `ea.Redelivered = true`).
   - Thông điệp hỏng JSON / `task is null` $\rightarrow$ `BasicNackAsync(..., requeue: false)` loại bỏ khỏi hàng đợi tránh vòng lặp vô hạn (*poison message*).
4. **`BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false)`:** Giới hạn mỗi worker chỉ giữ tối đa `1` thông điệp `Unacked` tại một thời điểm, giúp phân bổ công việc công bằng theo tốc độ thực của từng worker (`competing consumers`).

---

## 7. Phá thử `TaskQueueDemo` (Nhiệm vụ Slide 42)

| Thao tác | Dự đoán trước khi chạy | Kết quả thật | Giải thích |
|---|---|---|---|
| **Đặt `autoAck: true`, tắt worker khi đang xử lý** | Vì broker tự xóa thông điệp ngay khi đẩy xuống mạng mà không đợi worker xong, thông điệp đang làm dở sẽ bị mất khi worker tắt đột ngột. | Broker xóa ngay lúc giao; thông điệp đang xử lý **bị MẤT**, không quay lại hàng đợi (`Ready` không tăng lại). | Không có bước xác nhận sau xử lý nên RabbitMQ coi như giao xong ngay khi đẩy gói tin đi. |
| **Quên gọi `BasicAckAsync` (khi `autoAck: false`)** | Worker nhận tin xong nhưng không xác nhận nên cột `Unacked` tăng dần; khi worker ngắt kết nối, broker thu hồi về `Ready`. | Cột `Unacked` tăng và kẹt; ngay khi đóng worker, toàn bộ tin chưa ack tự động trả về `Ready`. | RabbitMQ giữ bản ghi chưa được `BasicAck` trong trạng thái `Unacked` cho tới khi kênh/kết nối đóng. |
| **Bên nhận gõ sai tên hàng đợi** | `QueueDeclareAsync` trên Consumer sẽ tạo một hàng đợi mới tên bị sai và chờ mãi, không báo lỗi gì. | Không ném ngoại lệ; tab `Queues` trên `15672` xuất hiện **2 hàng đợi**, `MessageSender` và `TaskProcessor` đứng lệch kênh. | `QueueDeclare` là lệnh "tạo nếu chưa có" nên sai tên không phải lỗi giao thức — dùng `Messaging.Contracts` để trình biên dịch bắt lỗi. |
| **Khai báo lại `demo.task.queue` với `durable: false`** | Broker từ chối vì `demo.task.queue` đã tồn tại với thuộc tính `durable: true` khác nhau. | *(Đã chạy kiểm chứng)*: `OperationInterruptedException: AMQP close-reason, initiated by Peer, code=406, text='PRECONDITION_FAILED - inequivalent arg 'durable' for queue 'demo.task.queue' in vhost '/': received 'false' but current is 'true''` | Các tham số khai báo hàng đợi có cùng tên phải khớp tuyệt đối; muốn đổi thuộc tính phải xóa hàng đợi cũ trên `15672` trước. |
| **`docker restart edusubmit-rabbitmq`** với 1 tin `Persistent = true` và 1 tin `Persistent = false` | Tin `Persistent = true` được ghi xuống đĩa trong hàng đợi `durable: true` nên còn nguyên sau khi broker khởi động lại; tin `Persistent = false` chỉ nằm RAM nên mất. | *(Đã chạy kiểm chứng thực tế)*: Trước restart `demo.task.queue` có **`Ready = 2`** (`ben-vung 1` và `tam-thoi-ram 1`). Sau `docker restart`, kiểm tra lại còn **`Ready = 1`**, và worker đọc ra đúng tin **`ben-vung 1`**. | Thuộc tính `Persistent = true` yêu cầu broker lưu thông điệp ra đĩa (kết hợp hàng đợi `durable: true`), còn tin không bền chỉ tồn tại trên RAM. |
| **Tắt RabbitMQ rồi chạy `MessageSender`** | Ứng dụng không kết nối được tới cổng `5672` và ném lỗi không chạm tới được broker. | *(Đã chạy kiểm chứng thực tế)*: `Unhandled exception. RabbitMQ.Client.Exceptions.BrokerUnreachableException: None of the specified endpoints were reachable` (`SocketException 10061: Connection failed, host 127.0.0.1:5672`). | Broker là điểm trung chuyển bắt buộc phải sống khi Producer gọi `CreateConnectionAsync()` / `BasicPublishAsync()`. |

**Minh chứng phá thử ca tắt RabbitMQ → `BrokerUnreachableException`:**

![Phá thử tắt RabbitMQ báo BrokerUnreachableException](anh/07-phathu-broker-tat.png)
