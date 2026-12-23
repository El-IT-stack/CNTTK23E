# Bài 6 - Xử lý bất đồng bộ với RabbitMQ và Worker Service

## 1. Thông tin sinh viên

- Họ tên: Đặng Quốc Trung
- MSSV: dtc245200016
- Lớp: CNTT K23E
- Nhánh: `bai6-dtc245200016`
- Môi trường: .NET SDK 10.0.102, Docker Engine 29.10.2, RabbitMQ 3.13.7

Ngày 17/12/2026, hai solution đã build lại thành công với **0 warning, 0 error**. Toàn bộ TaskQueueDemo, HTTP 202, BT1-BT4, 16 request REST, ACK/NACK, redelivery và các ca phá thử đã chạy với RabbitMQ thật. Thư mục `anh/` có 24 PNG chụp từ RabbitMQ Management và cửa sổ PowerShell thật.

## 2. Cấu trúc dự án

```text
Bai6/
|-- README.md
|-- anh/                              # 24 ảnh minh chứng thật
|-- scripts/
|   |-- verify-static.ps1
|   |-- Capture-Evidence.ps1
|   `-- Capture-RabbitMqManagement.ps1
|-- TaskQueueDemo/
|   |-- TaskQueueDemo.slnx
|   `-- src/
|       |-- Messaging.Contracts/
|       |-- MessageSender/
|       `-- TaskProcessor/
`-- AsyncQueueSubmissionSystem/
    |-- AsyncQueueSubmissionSystem.slnx
    |-- requests.http                  # 16 ca REST
    `-- src/
        |-- EduSubmit.Contracts/
        |-- Submission.Api/
        |-- Grading.Worker/
        `-- Notification.Worker/       # Thực nghiệm BT4
```

Sáu project chính là `Messaging.Contracts`, `MessageSender`, `TaskProcessor`, `EduSubmit.Contracts`, `Submission.Api` và `Grading.Worker`. `Notification.Worker` là project thực nghiệm bổ sung cho BT4.

## 3. Hướng dẫn chạy

### 3.1. RabbitMQ

```powershell
$env:Path += ";C:\Program Files\Docker\Docker\resources\bin"
docker run -d --name edusubmit-rabbitmq --rm `
  -p 127.0.0.1:5672:5672 `
  -p 127.0.0.1:15672:15672 `
  rabbitmq:3-management
docker exec edusubmit-rabbitmq rabbitmq-diagnostics ping
```

RabbitMQ Management: `http://localhost:15672`, tài khoản thực hành `guest / guest`.

### 3.2. Build

```powershell
dotnet build .\TaskQueueDemo\TaskQueueDemo.slnx --tl:off
dotnet build .\AsyncQueueSubmissionSystem\AsyncQueueSubmissionSystem.slnx --tl:off
powershell -ExecutionPolicy Bypass -File .\scripts\verify-static.ps1
```

### 3.3. TaskQueueDemo

```powershell
dotnet run --project .\TaskQueueDemo\src\MessageSender -- 5
dotnet run --project .\TaskQueueDemo\src\TaskProcessor
dotnet run --project .\TaskQueueDemo\src\TaskProcessor -- --Worker:Name=W2
```

Ca tạm thời, JSON hỏng và Priority:

```powershell
dotnet run --project .\TaskQueueDemo\src\MessageSender -- 1 tam-thoi
dotnet run --project .\TaskQueueDemo\src\MessageSender -- hong
dotnet run --project .\TaskQueueDemo\src\MessageSender -- 3 gap 3
```

### 3.4. EduSubmit

```powershell
dotnet run --project .\AsyncQueueSubmissionSystem\src\Submission.Api --urls http://localhost:5000
$env:WORKER_NAME = 'W1'
$env:GRADING_DELAY_SECONDS = '2'
dotnet run --project .\AsyncQueueSubmissionSystem\src\Grading.Worker
```

Mở `AsyncQueueSubmissionSystem/requests.http` bằng VS Code REST Client để chạy 16 request. Worker không mở cổng HTTP.

## 4. Vì sao API trả HTTP 202?

`202 Accepted` nghĩa là API đã tiếp nhận request và RabbitMQ đã xác nhận message, nhưng worker có thể chưa chấm xong. API không chờ thời gian chấm. Hàng đợi tách producer khỏi consumer và hấp thụ burst; nó không làm thuật toán chấm nhanh hơn.

| Mã | Ý nghĩa trong bài |
|---:|---|
| 200 | Thao tác đồng bộ thành công, ví dụ GET trạng thái. |
| 201 | Tài nguyên đã được tạo hoàn tất; không phù hợp luồng chấm còn đang chờ. |
| 202 | Message đã vào broker, xử lý nền còn tiếp diễn. |
| 503 | Broker không khả dụng; API không trả 202 giả. |

API chỉ trả 202 sau publisher confirmation. Khi broker tắt hoặc pause, API trả 503 và không đưa request vào queue.

## 5. Luồng năm bước

```mermaid
sequenceDiagram
    participant C as Client
    participant A as Submission.Api
    participant S as SubmissionStore
    participant R as RabbitMQ
    participant W as Grading.Worker
    C->>A: 1. POST /api/submissions
    A->>S: 2. Cấp ID, lưu Processing
    A->>R: 3. Publish GradingJobMessage (publisher confirm)
    A-->>C: 202 Accepted + Location
    R->>W: 4. Giao message (prefetch=1)
    W->>R: 5. Chấm xong, manual ACK
```

## 6. Các khái niệm RabbitMQ

- **Producer**: `MessageSender`, `Submission.Api`.
- **Consumer**: `TaskProcessor`, `Grading.Worker`, `Notification.Worker`.
- **Broker**: RabbitMQ giữ và phân phối message.
- **Connection** là kết nối TCP dài hạn; **channel** là kênh AMQP nhẹ trên connection.
- Default exchange dùng routing key bằng tên queue.
- Queue **durable** và message **persistent** tăng khả năng sống qua broker restart.
- **Ready**: chưa giao; **Unacked**: đã giao nhưng chưa ACK; **Total** = Ready + Unacked.
- **ACK** sau khi xử lý xong. **NACK** có thể `requeue=true` để giao lại hoặc `false` để loại.
- **Prefetch=1** giới hạn mỗi consumer giữ một message chưa ACK.
- **Competing consumers** chia message trong cùng queue, không broadcast.
- Manual ACK tạo ngữ nghĩa **at-least-once**: message có thể được giao lại; không khẳng định exactly-once.

## 7. Kết quả TaskQueueDemo

- Hoàn thành đủ 8 bước.
- Gửi 5 message khi worker tắt: Ready=5, Unacked=0.
- Hai worker chia thật: W1 nhận `0001, 0003, 0005`; W2 nhận `0002, 0004`.
- Message `tam-thoi` NACK và requeue một lần, sau đó log `GIAO LAI` và ACK.
- JSON hỏng NACK với `requeue=false`; worker không crash.
- Priority 3 được log và dùng delay 1 giây.
- Queue kết thúc Ready=0, Unacked=0.

### Phá thử TaskQueueDemo

| Thao tác | Dự đoán trước | Kết quả thật | Giải thích |
|---|---|---|---|
| NACK `tam-thoi` | Lần đầu requeue, lần giao lại ACK | PASS: có `GIAO LAI`, sau đó ACK | Kiểm tra `ea.Redelivered` ngăn requeue vô hạn. |
| Gửi JSON hỏng | Worker không crash, NACK không requeue | PASS: JSON hỏng bị loại, queue về 0 | Deserialize thất bại là lỗi vĩnh viễn. |
| Khai báo `durable=false` trên queue durable | `PRECONDITION_FAILED` | PASS: HTTP API 400, broker log `inequivalent arg durable` | Thuộc tính queue cùng tên phải khớp. |
| Tắt broker rồi chạy sender | Kết nối thất bại | PASS: `BrokerUnreachableException`, exit khác 0 | Không có broker ở 5672. |

## 8. Kết quả EduSubmit và BT1-BT4

### Luồng cơ bản

Bốn POST liên tiếp trả 202 và `Location`, queue đạt Ready=4. W1 chấm đủ submission 1001-1004 và queue về 0. Khi worker tắt, ba POST vẫn trả 202 trong 16-45 ms và queue đạt Ready=3; worker bật lại chấm đủ ba bài tồn.

| Độ dài `AnswerText.Trim()` | Điểm | Kết quả thật |
|---:|---:|---|
| Từ 80 ký tự | 10 | PASS |
| 40-79 | 8 | PASS |
| 12-39 | 6 | PASS |
| Dưới 12 | 3 | PASS |

### BT1 - Priority và validation

- Priority 3: HTTP 202, worker log `priority=3`.
- Priority 2: HTTP 202, worker log `priority=2`.
- Không truyền Priority: mặc định 1.
- Priority 9: HTTP 400, không vào queue.
- Thiếu `answerText`: HTTP 400, không vào queue.

### BT2 - Ba worker chia mười bài

| Worker | SubmissionId đã chấm | Số bài |
|---|---|---:|
| W1 | 1015, 1018, 1021 | 3 |
| W2 | 1016, 1019, 1022 | 3 |
| W3 | 1014, 1017, 1020, 1023 | 4 |
| Tổng | 10 ID, không trùng, không thiếu | 10 |

Mười POST mất 1083 ms. Ba worker là competing consumers với prefetch 1; phân bố 3/3/4 là kết quả thật của lần chạy này, không phải giá trị ghi cứng.

### BT3 - Dừng worker trước ACK

- W1 xử lý submission 1025 với delay 30 giây.
- Trước khi dừng: Ready=0, Unacked=1.
- Dừng cưỡng bức đúng PID W1: Ready=1, Unacked=0.
- W2 nhận lại đúng submission 1025, log `GIAO LAI`, chấm và ACK.
- Kết thúc: Ready=0, Unacked=0.

Đây là at-least-once. Sự cố sau khi ghi kết quả nhưng trước ACK có thể làm xử lý trùng; hệ thống thực tế cần idempotency theo `SubmissionId`.

### BT4 - Notification.Worker nghe chung queue

| Consumer | SubmissionId nhận | Số bài |
|---|---|---:|
| Grading.Worker | 1026 | 1 |
| Notification.Worker | 1027, 1028, 1029, 1030, 1031 | 5 |
| Tổng | 6 ID, không trùng | 6 |

Kết quả chứng minh hai consumer nghe cùng queue sẽ chia việc. Muốn grading, notification và audit đều nhận một event, cần fanout exchange và queue riêng cho từng dịch vụ. Đây là đề xuất mở rộng, không triển khai Bài 7.

### Phá thử EduSubmit

| Thao tác | Dự đoán trước | Kết quả thật | Giải thích |
|---|---|---|---|
| Thiếu `answerText` | 400, queue không tăng | PASS: HTTP 400 | Validation trước publish. |
| JSON hỏng | HTTP 400 | PASS: HTTP 400 | ASP.NET Core không bind được JSON. |
| Tắt RabbitMQ rồi POST | HTTP 503, không 202 | PASS: HTTP 503 | Broker không xác nhận publish. |
| Pause RabbitMQ rồi POST | Timeout giới hạn, HTTP 503 | PASS: HTTP 503 sau 5039 ms | Timeout 5 giây ngăn treo vô hạn. |
| Notification nghe chung queue | Hai worker chia message | PASS: Grading 1, Notification 5 | Competing consumers, không phải pub/sub. |

Sau các ca phá thử, container được unpause/khởi động lại và `rabbitmq-diagnostics ping` thành công.

## 9. requests.http

File có 16 ca và đã chạy đủ: GET 200, POST 202, GET Processing, GET 404, thiếu AnswerText 400, JSON hỏng 400, broker tắt 503, Priority 3, Priority 9, Priority mặc định, Priority 2, thiếu StudentId và bốn ngưỡng điểm 3/6/8/10. Kết quả: **16/16 PASS**.

## 10. Giới hạn

Bài 6 là hàng đợi một chiều. Worker chưa phát kết quả trở lại API, vì vậy GET `statusUrl` vẫn trả `Processing` sau khi worker chấm. Dự án không giả lập `Graded`, không thêm database, SignalR, gRPC hay result event của Bài 7.

## 11. Minh chứng

### TaskQueueDemo

![RabbitMQ Management](anh/task-rabbitmq-management.png)

![Build TaskQueueDemo](anh/task-build.png)

![MessageSender](anh/task-sender.png)

![Ready 5](anh/task-ready-5.png)

![Hai worker](anh/task-two-workers.png)

![ACK NACK](anh/task-ack-nack.png)

![Priority](anh/task-priority.png)

![Phá thử TaskQueueDemo](anh/task-pha-thu.png)

### EduSubmit

![Build EduSubmit](anh/edu-build.png)

![HTTP 202](anh/edu-api-202.png)

![Ready 4](anh/edu-ready-4.png)

![Worker chấm bài](anh/edu-worker.png)

![Ready 3](anh/edu-ready-3.png)

![Worker khởi động lại](anh/edu-worker-restart.png)

![BT1 Priority](anh/edu-bt1-priority.png)

![BT1 Invalid](anh/edu-bt1-invalid.png)

![BT2 Ba worker](anh/edu-bt2-three-workers.png)

![BT3 Trước khi dừng](anh/edu-bt3-before-kill.png)

![BT3 Sau khi dừng](anh/edu-bt3-after-kill.png)

![BT3 Giao lại](anh/edu-bt3-redelivered.png)

![BT4 Notification](anh/edu-bt4-notification.png)

![16 request REST](anh/edu-requests-http.png)

![Phá thử EduSubmit](anh/edu-pha-thu.png)

### Tổng kết

![Kiểm thử cuối](anh/bai6-kiem-thu.png)

Cả 24 PNG đã được mở kiểm tra: dung lượng lớn hơn 10 KB, kích thước tối thiểu 1576x908, không trắng/đen và nội dung khớp log thật.

## 12. Đối chiếu thang điểm trang 65

| Tiêu chí | Điểm tối đa | Minh chứng thực tế | Trạng thái |
|---|---:|---|---|
| Chạy được | 4 | Build 0/0; TaskQueueDemo gửi/nhận; POST 202; worker chấm; BT1 Priority/400 | Đạt |
| `requests.http` | 2 | 16 request, có ca broker tắt 503 và cách khởi động lại | Đạt |
| Giải thích | 2 | HTTP 202, sơ đồ 5 bước, Ready/Unacked, bảng BT2, trả lời BT4 | Đạt |
| Phá thử | 1 | Hai bảng 4 cột; Task 4 ca; EduSubmit 5 ca; có thiếu AnswerText | Đạt |
| Git và PR | 1 | Tối thiểu 8 commit; không bin/obj; chỉ sửa Bài 6 | PR chưa tạo theo yêu cầu |

Đây là đối chiếu minh chứng, không phải điểm chính thức của giảng viên.
