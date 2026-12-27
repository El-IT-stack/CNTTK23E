# Bài 6 – Xử lý bất đồng bộ với hàng đợi (RabbitMQ) và Worker Service

## 1. Giới thiệu Bài 6
Bài 6 triển khai mô hình xử lý bất đồng bộ dựa trên Message Queue (RabbitMQ) và .NET Worker Service (`BackgroundService`), tách biệt hoàn toàn khâu tiếp nhận yêu cầu (Producer) khỏi khâu xử lý nặng ở nền (Consumer/Worker).

## 2. Mục tiêu Phần 2 và Phần 3
- **Phần 2 (PI 6.2 – `TaskQueueDemo`)**: Làm chủ kỹ thuật lập trình RabbitMQ cơ bản với `RabbitMQ.Client` 7.2.2: khai báo hàng đợi bền vững (`durable: true`), gửi thông điệp bền vững (`Persistent = true`), nhận thông điệp theo cơ chế push (`AsyncEventingBasicConsumer`), ACK/NACK (`requeue=true/false`), giới hạn `BasicQosAsync` (`prefetchCount = 1`), cấu hình `appsettings.json`, phục hồi kết nối tự động, và luyện tập trường `Priority`.
- **Phần 3 (PI 6.3 – `AsyncQueueSubmissionSystem` / EduSubmit)**: Chuyển đổi chức năng chấm bài của hệ thống EduSubmit sang bất đồng bộ: `Submission.Api` tiếp nhận bài nộp, đẩy job vào queue `edusubmit.grading.jobs` và trả về **HTTP 202 Accepted** ngay lập tức; `Grading.Worker` nhận và chấm bài ở nền; kiểm chứng tình huống tắt worker, worker dừng đột ngột (at-least-once), chạy 3 worker song song (BT2), kiểm tra Priority (BT1), và hiện tượng competing consumers khi `Notification.Worker` nghe chung queue (BT4).

## 3. Yêu cầu môi trường
- .NET SDK `10.0.403` (tương thích .NET 8/9/10)
- `RabbitMQ.Client` phiên bản `7.2.2`
- RabbitMQ `3.13.7` (chạy trên Docker container `rabbitmq-bai6` với cổng AMQP `5672` và Management UI `15672`)

## 4. Cấu trúc thư mục
```text
Bai6/
├── .gitignore
├── README.md
├── TaskQueueDemo/
│   ├── TaskQueueDemo.slnx
│   └── src/
│       ├── Messaging.Contracts/
│       │   ├── QueueNames.cs
│       │   └── TaskMessage.cs
│       ├── MessageSender/
│       │   └── Program.cs
│       └── TaskProcessor/
│           ├── appsettings.json
│           ├── Options.cs
│           ├── Program.cs
│           └── Worker.cs
├── AsyncQueueSubmissionSystem/
│   ├── AsyncQueueSubmissionSystem.slnx
│   ├── requests.http
│   └── src/
│       ├── EduSubmit.Contracts/
│       │   ├── MessagingNames.cs
│       │   └── Contracts.cs
│       ├── Submission.Api/
│       │   ├── appsettings.json
│       │   ├── Program.cs
│       │   └── Services/
│       │       ├── RabbitMqPublisher.cs
│       │       └── SubmissionStore.cs
│       ├── Grading.Worker/
│       │   ├── appsettings.json
│       │   ├── Program.cs
│       │   └── Worker.cs
│       └── Notification.Worker/
│           ├── appsettings.json
│           ├── Program.cs
│           └── Worker.cs
├── anh/
│   ├── CD1.png
│   ├── CD2.png
│   ├── PT1.png
│   ├── PT2.png
│   ├── PT3a.png
│   ├── PT3b.png
│   ├── PT4a.png
│   └── PT4b.png
└── evidence/
    ├── Part2/
    └── Part3/
```

## 5. Kiến trúc TaskQueueDemo
- **Messaging.Contracts**: Chứa `QueueNames.TaskQueue = "demo.task.queue"` và `record TaskMessage(string TaskId, string TaskName, int Priority, DateTimeOffset CreatedAt)`.
- **MessageSender**: Console app đọc số lượng, prefix tên công việc và Priority (`1..3`), serialize JSON UTF-8, đặt `Persistent = true`, `ContentType = "application/json"`, `MessageId`, publish qua default exchange (`""`) với `routingKey = "demo.task.queue"`.
- **TaskProcessor**: Worker Service (`BackgroundService`) dùng singleton `IConnection` (`AutomaticRecoveryEnabled = true`, `NetworkRecoveryInterval = 10s`), `BasicQosAsync(0, PrefetchCount, false)`, `AsyncEventingBasicConsumer` (`autoAck: false`), xử lý 2 giây (hoặc 1 giây nếu `Priority == 3`), hỗ trợ ACK, NACK `requeue=true` (lỗi tạm thời), NACK `requeue=false` (JSON/dữ liệu lỗi), và in thống kê khi dừng.

## 6. Kiến trúc AsyncQueueSubmissionSystem
- **EduSubmit.Contracts**: Chứa `MessagingNames.GradingQueue = "edusubmit.grading.jobs"` và 4 record: `SubmitAssignmentRequest`, `GradingJobMessage`, `SubmissionAcceptedResponse`, `SubmissionStatusResponse`.
- **Submission.Api** (cổng `5000`): Cung cấp `GET /`, `POST /api/submissions` (kiểm tra dữ liệu & Priority `1..3`, cấp `SubmissionId` từ `SubmissionStore`, publish qua `RabbitMqPublisher`, trả `202 Accepted` kèm header `Location`), và `GET /api/submissions/{submissionId}` (trả `200 OK` hoặc `404 Not Found`).
- **Grading.Worker**: Console Worker nhận job từ `edusubmit.grading.jobs` (`autoAck: false`, `prefetchCount = 1`), chấm điểm theo độ dài `AnswerText` (≥80: 10đ, ≥40: 8đ, ≥12: 6đ, <12: 3đ) trong 2 giây, in `[GIAO LAI]` nếu `Redelivered == true`, và chỉ ACK sau khi chấm xong.
- **Notification.Worker**: Worker minh họa BT4 kết nối cùng queue `edusubmit.grading.jobs`.

## 7. Sơ đồ luồng Producer → RabbitMQ → Consumer
```text
[Client / MessageSender]
        │  HTTP POST /api/submissions (202 Accepted) hoặc BasicPublishAsync
        ▼
[Submission.Api / Producer] ──(AMQP 5672, Default Exchange "")──▶ [RabbitMQ Queue]
                                                                    │ (Push, autoAck=false, prefetch=1)
                                                                    ▼
                                                            [Grading.Worker / TaskProcessor]
                                                                    │ (Sau khi xử lý xong)
                                                                    ▼
                                                              [BasicAckAsync]
```

## 8. Hướng dẫn cấu hình RabbitMQ có sẵn trên máy
- Hệ thống sử dụng RabbitMQ tại `localhost:5672` (tài khoản mặc định `guest`/`guest`) và Management UI tại `http://localhost:15672`.
- Địa chỉ host được cấu hình tập trung trong `appsettings.json` (`RabbitMQ:HostName`) của `TaskProcessor`, `Submission.Api`, `Grading.Worker`, `Notification.Worker` hoặc biến môi trường `RABBITMQ_HOST` cho `MessageSender`.

## 9. Hướng dẫn build
```powershell
dotnet build TaskQueueDemo/TaskQueueDemo.slnx
dotnet build AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx
```

## 10. Hướng dẫn chạy MessageSender
```powershell
cd TaskQueueDemo
dotnet run --project src/MessageSender -- 5
# Hoặc kiểm thử Priority = 3:
dotnet run --project src/MessageSender -- 3 "gap" 3
```

## 11. Hướng dẫn chạy TaskProcessor
```powershell
cd TaskQueueDemo
dotnet run --project src/TaskProcessor -- --Worker:Name=W1
```

## 12. Hướng dẫn chạy Submission.Api
```powershell
cd AsyncQueueSubmissionSystem
dotnet run --project src/Submission.Api
```
API lắng nghe tại `http://localhost:5000`.

## 13. Hướng dẫn chạy Grading.Worker
```powershell
cd AsyncQueueSubmissionSystem
dotnet run --project src/Grading.Worker
```

## 14. Hướng dẫn chạy ba worker (BT2)
Mở 3 terminal trong `AsyncQueueSubmissionSystem`:
```powershell
# Terminal 1
$env:WORKER_NAME="W1"; dotnet run --project src/Grading.Worker
# Terminal 2
$env:WORKER_NAME="W2"; dotnet run --project src/Grading.Worker
# Terminal 3
$env:WORKER_NAME="W3"; dotnet run --project src/Grading.Worker
```

## 15. Danh sách API và cách kiểm thử requests.http
File kiểm thử: [requests.http](file:///d:/CNTTK23E/Sìn%20Văn%20Cương%20-%20dtc245200041/Bai6/AsyncQueueSubmissionSystem/requests.http)
- `GET /`: Kiểm tra API đang chạy.
- `POST /api/submissions`: Nộp bài mới (trả `202 Accepted` + `Location` nếu hợp lệ, `400 Bad Request` nếu thiếu `AnswerText`/`StudentId`/`AssignmentId`, `Priority` ngoài `1..3`, hoặc JSON lỗi; trả `503 Service Unavailable` nếu RabbitMQ tắt).
- `GET /api/submissions/{submissionId}`: Truy vấn trạng thái (`200 OK` hoặc `404 Not Found`).

## 16. Giải thích HTTP 202 Accepted
`202 Accepted` cho biết server đã tiếp nhận yêu cầu và đưa công việc vào hàng đợi xử lý nền (`Processing`), nhưng kết quả cuối cùng chưa hoàn thành tại thời điểm trả response. Kèm theo header `Location` (`/api/submissions/{id}`) để client theo dõi trạng thái sau đó.

## 17. Giải thích Ready và Unacked
- **Ready**: Số thông điệp đang nằm trong queue chờ được giao cho consumer.
- **Unacked**: Số thông điệp đã được RabbitMQ giao cho consumer nhưng chưa nhận được `BasicAck` (hoặc `BasicNack`). Nếu consumer mất kết nối trước khi ACK, RabbitMQ tự động chuyển các thông điệp Unacked về lại trạng thái Ready.

## 18. Giải thích ACK/NACK
- `BasicAckAsync`: Xác nhận đã xử lý thành công, RabbitMQ xóa thông điệp khỏi queue.
- `BasicNackAsync(..., requeue: true)`: Báo lỗi tạm thời, yêu cầu RabbitMQ đưa thông điệp quay lại queue để giao lại.
- `BasicNackAsync(..., requeue: false)`: Từ chối thông điệp lỗi vĩnh viễn (ví dụ JSON sai định dạng) để tránh vòng lặp vô hạn.

## 19. Giải thích Prefetch
`BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false)` giới hạn mỗi worker chỉ được giữ tối đa 1 thông điệp chưa ACK tại một thời điểm. Nhờ đó công việc được phân phối công bằng hơn giữa nhiều worker theo tốc độ xử lý thực tế.

## 20. Giải thích at-least-once
Cơ chế `autoAck = false` kết hợp ACK sau khi xử lý xong đảm bảo mỗi thông điệp được xử lý **ít nhất một lần** (at-least-once). Nếu worker bị tắt giữa chừng trước khi ACK, thông điệp sẽ được giao lại (`Redelivered = true`). Do đó, worker cần lưu ý khả năng nhận trùng thông điệp (cần thiết kế xử lý idempotent nếu cập nhật database thực tế).

## 21. Kết quả kiểm thử tắt worker (Bước 9 & Bước 10)
- **Tắt worker khi nộp bài**: Gửi 3 bài qua `POST /api/submissions` khi chưa bật `Grading.Worker` -> cả 3 request đều trả `202 Accepted`, RabbitMQ ghi nhận `edusubmit.grading.jobs`: `Ready = 3, Unacked = 0`. Khi bật `Grading.Worker`, cả 3 bài (`1001`, `1002`, `1003`) được chấm lần lượt và queue về `Ready = 0, Unacked = 0`.
- **Tắt worker đột ngột giữa chừng**: `W-CRASH` nhận bài -> `Ready = 0, Unacked = 1`. Sau khi tắt đột ngột `W-CRASH` trước khi ACK -> `Ready = 1, Unacked = 0`. Khi bật `W-BACKUP`, worker nhận lại bài với log `[GIAO LAI]` và chấm thành công (`score=8`).

## 22. Kết quả BT1, BT2, BT3, BT4
- **BT1 (Priority)**: `SubmitAssignmentRequest` và `GradingJobMessage` bổ sung `Priority = 1` mặc định. API chấp nhận `1..3`, trả `400` khi `priority = 9` hoặc thiếu `answerText`. Worker in `priority` trong log. *(Lưu ý: Priority trong bài này chỉ phục vụ truyền dữ liệu và hiển thị log, chưa cấu hình priority queue của RabbitMQ).*
- **BT2 (3 Workers song song – 10 bài nộp)**:

| Worker | Các bài đã chấm | Số bài |
| --- | --- | --- |
| W1 | 1001, 1004, 1007, 1010 | 4 |
| W2 | 1002, 1005, 1008 | 3 |
| W3 | 1003, 1006, 1009 | 3 |
| **Tổng** | **10 bài (1001–1010)** | **10** |

- **BT3 (Phân tích HTTP 202 & at-least-once)**: Đã hoàn thiện trong mục 16 và mục 20.
- **BT4 (`Notification.Worker` nghe chung queue)**: Khi chạy đồng thời `Grading.Worker` và `Notification.Worker` trên cùng queue `edusubmit.grading.jobs` và gửi 6 bài (`1001–1006`), `Grading.Worker` chỉ nhận 2 bài (`1001`, `1006`), còn `Notification.Worker` lấy mất 4 bài (`1002`, `1003`, `1004`, `1005`). Nguyên nhân là mô hình **competing consumers**: mỗi message trong một queue chỉ giao cho **một** consumer. **Giải pháp đề xuất**: sử dụng **Fanout Exchange** (ví dụ `edusubmit.submissions.fanout`) để phát tán bản sao thông điệp đến hai queue riêng biệt (`edusubmit.grading.jobs` cho `Grading.Worker` và `edusubmit.notifications` cho `Notification.Worker`).

## 23. Bảng phá thử TaskQueueDemo

| Thao tác | Dự đoán | Kết quả thực tế | Giải thích |
| --- | --- | --- | --- |
| Đặt `autoAck = true`, tắt worker khi đang xử lý | Thông điệp bị mất vì RabbitMQ xóa ngay khi giao. | Theo thiết kế mặc định của AMQP `autoAck=true`, broker xóa message ngay lúc gửi đi nên không thể khôi phục nếu worker tắt giữa chừng (code hiện tại giữ `autoAck=false` để đảm bảo an toàn). | `autoAck=true` không chờ xác nhận xử lý hoàn tất từ worker. |
| Quên gọi `BasicAckAsync` | Thông điệp kẹt ở trạng thái Unacked và được giao lại khi worker tắt. | Quan sát thực tế ở Bước 10: khi worker chưa ACK, queue giữ `Unacked = 1`; khi worker dừng, broker chuyển lại `Ready = 1`. | Broker chỉ xóa message khi nhận `BasicAckAsync`. |
| Khai báo lại queue `demo.task.queue` với `durable = false` | RabbitMQ báo lỗi xung đột tham số queue. | Lệnh `rabbitmqadmin declare queue name=demo.task.queue durable=false` báo lỗi: `inequivalent arg 'durable' for queue 'demo.task.queue' in vhost '/': received 'false' but current is 'true'`. | RabbitMQ không cho phép thay đổi thuộc tính `durable` của queue đã tồn tại. |
| Tắt RabbitMQ rồi chạy `MessageSender` | `MessageSender` không kết nối được và ném ngoại lệ. | `MessageSender` báo lỗi `BrokerUnreachableException: None of the specified endpoints were reachable` (`SocketException 10061`). | Không có broker lắng nghe tại `localhost:5672`. |

## 24. Bảng phá thử EduSubmit

| Mã | Thao tác | Dự đoán | Kết quả thực tế | Giải thích | Ảnh minh chứng |
| --- | --- | --- | --- | --- | --- |
| **PT1** | `POST /api/submissions` thiếu `answerText` | Trả về HTTP `400 Bad Request`, không đẩy vào queue. | Trả về HTTP `400` với `{"error":"AssignmentId, StudentId va AnswerText la bat buoc."}`. | Endpoint kiểm tra dữ liệu đầu vào trước khi publish. | ![PT1](anh/PT1.png) |
| **PT2** | `POST /api/submissions` với JSON không hợp lệ | Trả về HTTP `400 Bad Request`. | Trả về HTTP `400` (`BadHttpRequestException` do `JsonReaderException`). | Model binding JSON thất bại trước khi vào handler. | ![PT2](anh/PT2.png) |
| **PT3** | Tắt RabbitMQ rồi `POST /api/submissions` (`PT3a`) & Tắt worker đột ngột giữa chừng (`PT3b`) | API trả `503` khi mất broker; thông điệp Unacked được giao lại khi worker tắt trước khi ACK. | `PT3a`: Trả về HTTP `503 Service Unavailable` (`None of the specified endpoints were reachable`). `PT3b`: `W-CRASH` tắt khi chưa ACK -> `Ready = 1`, `W-BACKUP` nhận lại `[GIAO LAI]` và chấm thành công. | `RabbitMqPublisher` ném `BrokerUnreachableException` khi broker tắt; cơ chế `autoAck = false` đảm bảo broker chỉ xóa message sau `BasicAckAsync`. | ![PT3a](anh/PT3a.png)<br>![PT3b](anh/PT3b.png) |
| **PT4** | `Notification.Worker` nghe chung queue `edusubmit.grading.jobs` | `Notification.Worker` lấy mất một phần bài chấm. | Gửi 6 bài (`1001–1006`): `Grading.Worker` chỉ chấm 2 bài (`1001`, `1006`) (`PT4a`), `Notification.Worker` lấy mất 4 bài (`1002–1005`) (`PT4b`). | Hai consumer trên cùng một queue hoạt động theo cơ chế competing consumers. | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |

## 25. Ảnh minh chứng theo từng bước

### Ảnh tổng hợp quy định nộp bài (`anh/`)
- **CD1 – Chạy được `Submission.Api`** (`GET /`, `POST /api/submissions` -> `202 Accepted` + `Location`, `GET /api/submissions/1001` -> `200 OK`):
  ![CD1](anh/CD1.png)
- **CD2 – Chạy được `Grading.Worker`** (nhận và chấm điểm bài nộp từ `edusubmit.grading.jobs`):
  ![CD2](anh/CD2.png)

### Phần 2 – TaskQueueDemo
- Queue `demo.task.queue` có `Ready = 5, Unacked = 0` trên RabbitMQ Management:
  ![Ready 5](evidence/Part2/01-rabbitmq-queues-ready.png)
- `MessageSender` gửi 5 công việc:
  ![MessageSender](evidence/Part2/02-message-sender.png)
- `TaskProcessor` nhận và xử lý công việc:
  ![Worker Consumption](evidence/Part2/03-worker-consumption.png)
- Kiểm thử ACK, NACK (`requeue=true`) và NACK (`requeue=false` cho JSON lỗi):
  ![ACK NACK](evidence/Part2/04-ack-nack.png)
- Hai worker `W1` và `W2` cùng xử lý từ một queue:
  ![Two Workers](evidence/Part2/05-two-workers.png)
- Kiểm thử `PrefetchCount = 1` (`Ready = 1, Unacked = 2` cho 2 worker):
  ![Prefetch](evidence/Part2/06-prefetch.png)

### Phần 3 – AsyncQueueSubmissionSystem (EduSubmit)
- API trả `202 Accepted` kèm `Location` và `GET /api/submissions/1001`:
  ![API 202](evidence/Part3/01-api-202-accepted.png)
- RabbitMQ Management hiển thị `edusubmit.grading.jobs` có `Ready = 3, Unacked = 0` khi tắt worker:
  ![Ready 3](evidence/Part3/02-rabbitmq-ready-3.png)
- `Grading.Worker` nhận và chấm điểm các bài nộp:
  ![Worker Grading](evidence/Part3/03-worker-grading.png)
- Queue trở về `Ready = 0, Unacked = 0` sau khi chấm xong:
  ![Queue Empty](evidence/Part3/04-queue-empty.png)
- Trạng thái `Unacked = 1` trước khi worker dừng đột ngột:
  ![Worker Crash Unacked](evidence/Part3/05-worker-crash-unacked.png)
- Sau khi tắt `W-CRASH` (`Ready = 1, Unacked = 0`) và `W-BACKUP` nhận lại bài `[GIAO LAI]`:
  ![Message Requeued](evidence/Part3/06-message-requeued.png)
- Ba worker `W1`, `W2`, `W3` cùng chấm 10 bài nộp (BT2):
  ![Three Workers](evidence/Part3/07-three-workers.png)
- Kiểm thử validation `404`, thiếu `answerText` (`400`), `priority = 9` (`400`), JSON lỗi (`400`) (BT1):
  ![Priority Validation](evidence/Part3/08-priority-validation.png)
- `Grading.Worker` và `Notification.Worker` cạnh tranh trên cùng queue (BT4):
  ![Notification Competing Consumers](evidence/Part3/09-notification-competing-consumers.png)

## 26. Những giới hạn còn tồn tại
- `SubmissionStore` lưu trạng thái trong bộ nhớ (`ConcurrentDictionary<int, string>`) nên dữ liệu mất khi khởi động lại `Submission.Api`, và `Grading.Worker` chưa cập nhật ngược trạng thái `"Graded"` về `Submission.Api` (theo đúng phạm vi lưu trữ trong bộ nhớ của Bài 6).
- Trường `Priority` mới dừng ở mức truyền dữ liệu và hiển thị log, chưa cấu hình `x-max-priority` trên RabbitMQ queue.
