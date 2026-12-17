# Bài 6 - Xử lý bất đồng bộ với RabbitMQ và Worker Service

## 1. Thông tin sinh viên

- Họ tên: Đặng Quốc Trung
- MSSV: dtc245200016
- Lớp: CNTT K23E
- Bài thực hành: Bài 6 - Hàng đợi RabbitMQ và Worker
- Nhánh: `bai6-dtc245200016`

## Trạng thái xác minh

Ngày 17/12/2026, cả hai solution đã build thật bằng .NET SDK 10.0.102 với **0 warning, 0 error**. Các ca HTTP không cần broker đã chạy thật: GET gốc 200, GET ID lạ 404, thiếu `answerText` 400, Priority 9 trả 400, JSON hỏng trả 400, và POST hợp lệ khi broker không có trả 503 thay vì 202.

Máy kiểm thử hiện không có lệnh Docker và không có RabbitMQ cục bộ. Vì vậy, các kết quả phụ thuộc broker, BT2-BT4 và ảnh RabbitMQ Management được ghi là **chưa chạy**, không dùng số liệu giả lập.

## 2. Cấu trúc dự án

```text
Bai6/
|-- README.md
|-- anh/                              # Chỉ chứa ảnh chụp thật
|-- scripts/verify-static.ps1         # Build và test HTTP không phụ thuộc broker
|-- TaskQueueDemo/
|   |-- TaskQueueDemo.slnx
|   `-- src/
|       |-- Messaging.Contracts/      # TaskMessage và tên queue
|       |-- MessageSender/             # Producer console
|       `-- TaskProcessor/             # .NET Worker Service
`-- AsyncQueueSubmissionSystem/
    |-- AsyncQueueSubmissionSystem.slnx
    |-- requests.http                  # 16 ca REST
    `-- src/
        |-- EduSubmit.Contracts/       # Hợp đồng API/message
        |-- Submission.Api/            # Minimal API cổng 5000
        |-- Grading.Worker/             # Consumer chấm bài
        `-- Notification.Worker/        # Consumer thực nghiệm BT4
```

Sáu project chính là `Messaging.Contracts`, `MessageSender`, `TaskProcessor`, `EduSubmit.Contracts`, `Submission.Api`, `Grading.Worker`. `Notification.Worker` là project thực nghiệm bổ sung cho BT4.

## 3. Hướng dẫn chạy

### 3.1. Khởi động RabbitMQ

Cài Docker Desktop và bảo đảm `docker info` thành công, sau đó chạy:

```powershell
docker run -d --name edusubmit-rabbitmq --rm `
  -p 127.0.0.1:5672:5672 `
  -p 127.0.0.1:15672:15672 `
  rabbitmq:3-management
docker exec edusubmit-rabbitmq rabbitmq-diagnostics ping
```

Mở `http://localhost:15672`, đăng nhập `guest / guest`. Container này chỉ dùng cho Bài 6; không xóa queue hay container của ứng dụng khác.

### 3.2. Build và kiểm tra tĩnh

```powershell
dotnet build .\TaskQueueDemo\TaskQueueDemo.slnx --tl:off
dotnet build .\AsyncQueueSubmissionSystem\AsyncQueueSubmissionSystem.slnx --tl:off
powershell -ExecutionPolicy Bypass -File .\scripts\verify-static.ps1
```

### 3.3. TaskQueueDemo

Gửi năm việc khi worker chưa chạy:

```powershell
dotnet run --project .\TaskQueueDemo\src\MessageSender -- 5
docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged durable
```

Kết quả cần quan sát: `demo.task.queue`, Ready=5, Unacked=0. Sau đó chạy hai worker ở hai terminal:

```powershell
dotnet run --project .\TaskQueueDemo\src\TaskProcessor
dotnet run --project .\TaskQueueDemo\src\TaskProcessor -- --Worker:Name=W2
```

Ca NACK tạm thời, JSON hỏng và Priority:

```powershell
dotnet run --project .\TaskQueueDemo\src\MessageSender -- 1 tam-thoi
dotnet run --project .\TaskQueueDemo\src\MessageSender -- hong
dotnet run --project .\TaskQueueDemo\src\MessageSender -- 3 gap 3
```

`tam-thoi` chỉ requeue một lần; lần giao lại được ACK. JSON hỏng bị NACK với `requeue=false`. Priority 3 được xử lý trong 1 giây; Priority 1/2 dùng `Worker:DelaySeconds`.

### 3.4. EduSubmit

Mở API và worker trong hai terminal:

```powershell
dotnet run --project .\AsyncQueueSubmissionSystem\src\Submission.Api --urls http://localhost:5000
$env:WORKER_NAME = 'W1'
$env:GRADING_DELAY_SECONDS = '2'
dotnet run --project .\AsyncQueueSubmissionSystem\src\Grading.Worker
```

Mở `AsyncQueueSubmissionSystem/requests.http` bằng VS Code REST Client và chạy từng request. File có 16 ca, trong đó có 10 ca bắt buộc, bốn ngưỡng điểm và hai ca validation bổ sung.

## 4. Vì sao API trả HTTP 202?

`202 Accepted` nghĩa là API đã tiếp nhận yêu cầu và publish thông điệp thành công, nhưng worker chưa chắc đã chấm xong. API không chờ hai giây mô phỏng chấm bài. Hàng đợi tách producer khỏi consumer và hấp thụ burst; nó không làm thuật toán chấm nhanh hơn.

| Mã | Ý nghĩa trong bối cảnh này |
|---:|---|
| 200 | Yêu cầu đồng bộ đã thành công, ví dụ GET trạng thái. |
| 201 | Một tài nguyên đã được tạo hoàn tất. Bài này không dùng cho luồng chấm bất đồng bộ. |
| 202 | Đã xếp việc vào broker; xử lý nền còn tiếp diễn. |
| 503 | Broker không khả dụng; API không trả 202 giả. |

API tạo ID, lưu `Processing`, publish với publisher confirms, rồi mới trả 202 kèm `Location`. Nếu publish thất bại, bản ghi trong bộ nhớ được chuyển sang `PublishFailed` và client nhận 503.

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
    A->>R: 3. Publish GradingJobMessage (confirm)
    A-->>C: 202 Accepted + Location
    R->>W: 4. Giao message (prefetch=1)
    W->>R: 5. Chấm xong, manual ACK
```

## 6. Các khái niệm RabbitMQ đã dùng

- **Producer**: `MessageSender` và `Submission.Api`; tạo/publish message.
- **Consumer**: `TaskProcessor`, `Grading.Worker`, `Notification.Worker`; nhận message từ queue.
- **Broker**: RabbitMQ, giữ và phân phối message giữa producer/consumer.
- **Connection**: kết nối TCP dài hạn. **Channel**: kênh AMQP nhẹ trên connection.
- **Default exchange**: exchange tên rỗng; routing key bằng đúng tên queue.
- **Durable queue**: metadata queue tồn tại sau restart broker. **Persistent message**: yêu cầu broker lưu message bền vững. Cần cả hai để tăng khả năng sống qua restart.
- **Ready**: message chưa giao. **Unacked**: đã giao nhưng consumer chưa ACK. **Total** = Ready + Unacked.
- **ACK**: xác nhận xử lý xong. **NACK**: từ chối; `requeue=true` để giao lại, `false` để loại khỏi queue này.
- **Prefetch=1**: mỗi consumer chỉ giữ một message chưa ACK, giúp chia việc công bằng hơn.
- **Competing consumers**: nhiều consumer nghe cùng queue sẽ chia message, không phải mỗi consumer đều nhận mọi message.
- **At-least-once**: message có thể được giao lại nếu worker dừng trước ACK; handler thực tế nên idempotent. Không khẳng định exactly-once.

## 7. TaskQueueDemo - tám bước và phá thử

Tám bước đã hiện thực trong code: queue durable; solution ba project; hợp đồng dùng chung; producer persistent; Worker Service; consumer callback; manual ACK/NACK + prefetch; cấu hình/vòng đời. Producer kiểm tra số lượng/Priority trước khi kết nối. Worker in tổng ACK và NACK khi dừng.

### Bảng phá thử TaskQueueDemo

| Thao tác | Dự đoán trước khi chạy | Kết quả thật | Giải thích |
|---|---|---|---|
| `autoAck=true`, dừng worker giữa xử lý | Message mất khỏi queue dù việc chưa xong | Chưa chạy - thiếu Docker/RabbitMQ | Auto ACK xác nhận ngay khi giao. |
| Không ACK, dừng worker | Unacked chuyển về Ready | Chưa chạy - thiếu Docker/RabbitMQ | Connection đóng làm broker requeue. |
| Worker dùng sai tên queue | Queue đúng vẫn Ready, worker không nhận | Chưa chạy - thiếu Docker/RabbitMQ | Consumer chỉ nhận từ queue đã subscribe. |
| Khai báo lại `durable=false` | Channel bị `PRECONDITION_FAILED` | Chưa chạy - thiếu Docker/RabbitMQ | Thuộc tính queue cùng tên phải khớp. |
| Restart broker | Durable+persistent còn; non-persistent không được bảo đảm | Chưa chạy - thiếu Docker/RabbitMQ | Queue và message cần được cấu hình bền vững. |
| Tắt broker rồi chạy sender | Kết nối thất bại, sender không báo đã gửi | Chưa chạy - thiếu Docker/RabbitMQ | Không có broker ở cổng 5672. |

Không commit bất kỳ phiên bản cố tình sai nào sau phá thử.

## 8. EduSubmit và BT1-BT4

### API, Priority và chấm điểm

API xác thực `studentId`, `answerText`, Priority 1-3 trước khi tạo message. Không truyền Priority thì mặc định 1; Priority 2/3 hợp lệ; Priority 9 trả 400 và không vào queue. Worker log Priority, chấm sau 2 giây, rồi mới ACK.

| Độ dài `AnswerText.Trim()` | Điểm |
|---:|---:|
| Từ 80 ký tự | 10 |
| 40-79 | 8 |
| 12-39 | 6 |
| Dưới 12 | 3 |

### Kết quả HTTP đã chạy thật không có broker

| Ca | Kết quả ngày 17/12/2026 |
|---|---|
| GET `/` | PASS - 200 |
| GET ID không tồn tại | PASS - 404 |
| Thiếu `answerText` | PASS - 400 |
| Priority=9 | PASS - 400 |
| JSON hỏng | PASS - 400 |
| POST hợp lệ khi broker vắng | PASS - 503, không trả 202 giả |

### BT2 - ba worker, mười bài

Chạy W1/W2/W3 với `prefetch=1`, gửi 10 request hợp lệ, rồi điền bảng từ log thật. Không ghi cứng phân bố 3/3/4.

| Worker | SubmissionId đã chấm | Số bài |
|---|---|---:|
| W1 | Chưa chạy - thiếu RabbitMQ | - |
| W2 | Chưa chạy - thiếu RabbitMQ | - |
| W3 | Chưa chạy - thiếu RabbitMQ | - |
| Tổng | Chưa có dữ liệu thật | - |

Ba worker là competing consumers. Prefetch 1 hạn chế mỗi worker giữ một bài chưa ACK và cho phép scale worker độc lập với API.

### BT3 - dừng trước ACK

Chạy W1 với `GRADING_DELAY_SECONDS=10`, gửi một bài, chụp Ready=0/Unacked=1, dừng đúng W1, chụp Ready=1/Unacked=0, sau đó chạy W2. Log phải có cùng SubmissionId và `GIAO LAI`. Đây là at-least-once; sự cố sau khi ghi kết quả nhưng trước ACK có thể làm xử lý trùng.

Kết quả thật: **chưa chạy do thiếu Docker/RabbitMQ**.

### BT4 - Notification.Worker nghe chung queue

`Notification.Worker` cố tình subscribe `edusubmit.grading.jobs` và ACK. Khi chạy cùng `Grading.Worker`, hai consumer chia message; bài bị Notification.Worker lấy sẽ không được Grading.Worker chấm trong lần đó. Kết quả thật: **chưa chạy do thiếu Docker/RabbitMQ**.

Muốn grading, notification và audit đều nhận một sự kiện, không cho cả ba nghe chung một queue. `Grading.Worker` nên phát `SubmissionGraded` vào fanout exchange; mỗi dịch vụ bind queue riêng. Đây chỉ là phương án mở rộng, không triển khai nội dung Bài 7.

### Bảng phá thử EduSubmit

| Thao tác | Dự đoán trước | Kết quả chạy thật | Giải thích |
|---|---|---|---|
| Thiếu `answerText` | 400, queue không tăng | PASS - 400 | BT1 chặn dữ liệu trước publish. |
| JSON hỏng | 400 | PASS - 400 | ASP.NET Core không bind được request. |
| Broker tắt rồi POST | 503, không 202 | PASS - 503 khi không có broker cục bộ | Publish thất bại; API không báo tiếp nhận giả. |
| Pause container rồi POST | Timeout giới hạn và 503 | Chưa chạy - thiếu Docker | Publisher dùng timeout 5 giây. |
| Notification nghe chung queue | Hai worker chia bài | Chưa chạy - thiếu Docker | Cùng queue là competing consumers. |
| Worker nghe sai queue | Queue đúng vẫn Ready | Chưa chạy - thiếu Docker | Routing/subscription không khớp. |

## 9. Giới hạn của Bài 6

Hệ thống là hàng đợi một chiều: API publish, worker chấm và ACK. Worker chưa báo điểm về API, nên GET `statusUrl` vẫn là `Processing` sau khi worker chấm. Không giả lập `Graded`, không thêm database, SignalR, gRPC, fanout hay result event của Bài 7.

Trong sản phẩm thực tế có thể thêm `SubmissionGraded` event hoặc endpoint nội bộ để cập nhật trạng thái, kèm idempotency theo `SubmissionId`.

## 10. Minh chứng

Thư mục `anh/` hiện chưa có PNG vì máy không có Docker/RabbitMQ và trình điều khiển browser không khả dụng. README không nhúng ảnh không tồn tại và không dùng ảnh giả.

Các ảnh bắt buộc cần chụp sau khi Docker được cài:

1. TaskQueueDemo Ready=5, Unacked=0.
2. EduSubmit worker tắt: Ready=3, Unacked=0.
3. BT3 trước dừng: Ready=0, Unacked=1.
4. BT3 sau dừng: Ready=1, Unacked=0.
5. Log `GIAO LAI` cùng SubmissionId.
6. Log Priority=3 và hai response 400 cho Priority=9/thiếu answerText.

Chỉ cập nhật bảng BT2, các bảng phá thử và liên kết PNG bằng số liệu chạy thật.

## Đối chiếu tiêu chí

| Tiêu chí | Điểm tối đa | Minh chứng hiện có | Trạng thái |
|---|---:|---|---|
| Chạy được | 4 | Hai solution build 0/0; HTTP 200/400/404/503 thật | Chưa đủ do chưa chạy RabbitMQ |
| `requests.http` | 2 | 16 ca có ca broker tắt, Priority 3/9 và score | File đủ; chưa chạy toàn bộ |
| Giải thích | 2 | 202, sơ đồ 5 bước, Ready/Unacked, BT2/BT4 | Đạt về nội dung |
| Phá thử | 1 | Hai bảng 4 cột; ba ca EduSubmit đã chạy | Chưa đủ ca broker |
| Git và PR | 1 | Nhiều commit Bài 6, `.gitignore` loại bin/obj | PR chưa tạo theo yêu cầu sinh viên |

Đây không phải điểm chính thức; giảng viên là người chấm bài.
