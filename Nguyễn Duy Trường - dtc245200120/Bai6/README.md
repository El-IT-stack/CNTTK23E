# Bài 6 – Xử lý bất đồng bộ với hàng đợi (RabbitMQ) và Worker Service

**Họ và tên:** Nguyễn Duy Trường  
**Mã sinh viên:** DTC245200120  
**Học phần:** Phát triển ứng dụng phân tán  
**Giảng viên:** TS. Dương Thu Mây

> **Thông tin kiểm thử thực tế:** Toàn bộ 8 ảnh minh chứng (`CD1.png`, `CD2.png`, `PT1.png`, `PT2.png`, `PT3a.png`, `PT3b.png`, `PT4a.png`, `PT4b.png`) và kết quả chạy trong mục 21–25 được thực thi trực tiếp trên máy của sinh viên (`Nguyễn Duy Trường - dtc245200120`, commit `cd7fb481` cho `CD1/CD2/PT3/PT4` và commit `51bbcf0f` cho `PT1/PT2`) với .NET SDK `10.0.403` và RabbitMQ Server `4.4.2` / Erlang OTP `29.2` chạy trên Windows (`localhost:5672`, Management UI `http://localhost:15672`).

## 1. Giới thiệu Bài 6
Bài 6 triển khai mô hình xử lý bất đồng bộ dựa trên Message Queue (RabbitMQ) và .NET Worker Service (`BackgroundService`), tách biệt hoàn toàn khâu tiếp nhận yêu cầu (Producer) khỏi khâu xử lý nặng ở nền (Consumer/Worker).

## 2. Mục tiêu Phần 2 và Phần 3
- **Phần 2 (PI 6.2 – `TaskQueueDemo`)**: Làm chủ kỹ thuật lập trình RabbitMQ cơ bản với `RabbitMQ.Client` 7.2.2: khai báo hàng đợi bền vững (`durable: true`), gửi thông điệp bền vững (`Persistent = true`), nhận thông điệp theo cơ chế push (`AsyncEventingBasicConsumer`), ACK/NACK (`requeue=true/false`), giới hạn `BasicQosAsync` (`prefetchCount = 1`), cấu hình `appsettings.json`, phục hồi kết nối tự động, và luyện tập trường `Priority`.
- **Phần 3 (PI 6.3 – `AsyncQueueSubmissionSystem` / EduSubmit)**: Chuyển đổi chức năng chấm bài của hệ thống EduSubmit sang bất đồng bộ: `Submission.Api` tiếp nhận bài nộp, đẩy job vào queue `edusubmit.grading.jobs` và trả về **HTTP 202 Accepted** ngay lập tức; `Grading.Worker` nhận và chấm bài ở nền; kiểm chứng tình huống tắt worker, worker dừng đột ngột (at-least-once), chạy 3 worker song song (BT2), kiểm tra Priority (BT1), và hiện tượng competing consumers khi `Notification.Worker` nghe chung queue (BT4).

## 3. Yêu cầu môi trường
- .NET SDK `10.0.403` (tương thích với `TargetFramework` của các project, kiểm tra bằng `dotnet --list-sdks`).
- `RabbitMQ.Client` phiên bản `7.2.2`.
- RabbitMQ `4.4.2` + Erlang OTP `29.2` (cổng AMQP `5672`, Management UI `http://localhost:15672`, tài khoản mặc định `guest`/`guest`) — có thể chạy qua Docker (`rabbitmq:3-management`) hoặc RabbitMQ Server trực tiếp trên Windows.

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
└── anh/
    ├── CD1.png
    ├── CD2.png
    ├── PT1.png
    ├── PT2.png
    ├── PT3a.png
    ├── PT3b.png
    ├── PT4a.png
    └── PT4b.png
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

## 8. Khởi động và cấu hình RabbitMQ

Theo tài liệu giảng viên, mở Docker Desktop và chạy trong một terminal riêng:

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

- Hệ thống sử dụng RabbitMQ tại `localhost:5672` (tài khoản mặc định `guest`/`guest`) và Management UI tại `http://localhost:15672`.
- Địa chỉ host được cấu hình tập trung trong `appsettings.json` (`RabbitMQ:HostName`) của `TaskProcessor`, `Submission.Api`, `Grading.Worker`, `Notification.Worker` hoặc biến môi trường `RABBITMQ_HOST` cho `MessageSender`.

## 9. Hướng dẫn build

Chạy từ thư mục `Bai6`:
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
File kiểm thử: [requests.http](AsyncQueueSubmissionSystem/requests.http)
- `GET /`: Kiểm tra API đang chạy.
- `POST /api/submissions`: Nộp bài mới (trả `202 Accepted` + `Location` khi có `AssignmentId`, `StudentId` và `Priority` trong `1..3`; trả `400 Bad Request` nếu thiếu `AssignmentId`/`StudentId`, `Priority` ngoài `1..3` hoặc JSON lỗi; khi gửi thiếu `AnswerText` theo ca phá thử `PT1`, API vẫn trả `202 Accepted` để minh chứng lỗi tại `Grading.Worker` và `Unacked = 1`; khi tắt RabbitMQ theo ca phá thử `PT2`, API phát sinh `BrokerUnreachableException` trả `HTTP 500 Internal Server Error`).
- `GET /api/submissions/{submissionId}`: Truy vấn trạng thái (`200 OK` hoặc `404 Not Found`).

## 16. Trả lời 3 câu hỏi giải thích

### Câu 1 – Giải thích HTTP 202 Accepted
`HTTP 202 Accepted` cho biết server (`Submission.Api`) đã tiếp nhận yêu cầu nộp bài và đưa tác vụ chấm bài vào hàng đợi RabbitMQ (`edusubmit.grading.jobs`) với trạng thái ban đầu là `Processing`, nhưng việc chấm điểm chưa hoàn tất tại thời điểm trả response. Khác với `200 OK` (đã có kết quả cuối cùng) hay `201 Created` (đã tạo xong tài nguyên hoàn chỉnh), `202 Accepted` phù hợp cho xử lý bất đồng bộ có thời gian chờ dài. Response đi kèm header `Location` (`/api/submissions/{id}`) để client chủ động gọi `GET /api/submissions/{id}` theo dõi trạng thái sau đó.

### Câu 2 – Giải thích Ready, Unacked, ACK/NACK và Prefetch
- **Ready**: Số thông điệp đang nằm trong hàng đợi chờ được RabbitMQ đẩy sang consumer.
- **Unacked**: Số thông điệp đã được RabbitMQ giao cho một consumer nhưng broker chưa nhận được xác nhận `BasicAckAsync` (hoặc `BasicNackAsync`). Nếu consumer gặp lỗi không ACK (như `PT1`) thì thông điệp nằm kẹt ở `Unacked`; nếu consumer mất kết nối / tắt đột ngột trước khi ACK (như `PT3a`), RabbitMQ tự động chuyển các thông điệp `Unacked` quay lại `Ready` để giao cho consumer khác.
- **ACK/NACK (`autoAck = false`)**:
  - `BasicAckAsync`: Xác nhận đã xử lý thành công, RabbitMQ xóa thông điệp khỏi hàng đợi.
  - `BasicNackAsync(..., requeue: true)`: Báo lỗi tạm thời, yêu cầu RabbitMQ đưa thông điệp quay lại hàng đợi để thử lại.
  - `BasicNackAsync(..., requeue: false)`: Từ chối thông điệp lỗi vĩnh viễn (ví dụ JSON sai định dạng) để tránh lặp vô hạn.
- **Prefetch (`BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false)`)**: Giới hạn mỗi worker chỉ được giữ tối đa 1 thông điệp chưa ACK tại một thời điểm. Nhờ vậy khi chạy nhiều worker song song (BT2), RabbitMQ phân phối công việc công bằng theo tốc độ xử lý thực tế thay vì dồn hết về một worker.

### Câu 3 – Giải thích cơ chế at-least-once và competing consumers
- **At-least-once**: Nhờ bật `autoAck = false` và chỉ gọi `BasicAckAsync` sau khi hoàn thành xử lý, mỗi thông điệp đã vào queue được đảm bảo xử lý **ít nhất một lần**. Nếu worker dừng đột ngột giữa chừng trước khi ACK (`PT3a` → `PT3b`), broker giao lại thông điệp đó cho worker khác với cờ `Redelivered = true` (`[GIAO LAI]`). Hệ quả là cùng một bài nộp có thể được xử lý lặp lại (trùng lặp), nên hệ thống thực tế cần thiết kế thao tác lưu kết quả có tính **idempotent** (ví dụ kiểm tra `SubmissionId` trước khi ghi DB).
- **Competing consumers (`Notification.Worker` – BT4)**: Khi hai dịch vụ khác vai trò (`Grading.Worker` và `Notification.Worker`) cùng lắng nghe một hàng đợi duy nhất (`edusubmit.grading.jobs`), RabbitMQ chia mỗi message cho đúng một consumer, làm mất bài chấm. Cách khắc phục là dùng **Fanout Exchange** để nhân bản thông điệp sang hai hàng đợi riêng biệt (`edusubmit.grading.jobs` và `edusubmit.notifications`).

## 17. Tóm tắt Ready và Unacked
- **Ready**: Thông điệp đang chờ trong queue chưa giao cho consumer.
- **Unacked**: Thông điệp đã giao cho consumer nhưng chưa được ACK/NACK.

## 18. Tóm tắt ACK/NACK
- `BasicAckAsync`: Xác nhận xử lý xong, xóa khỏi queue.
- `BasicNackAsync(..., requeue: true)`: Lỗi tạm thời, trả lại queue.
- `BasicNackAsync(..., requeue: false)`: Lỗi dữ liệu vĩnh viễn, loại bỏ không requeue.

## 19. Tóm tắt Prefetch
`BasicQosAsync(0, 1, false)` giới hạn mỗi worker giữ tối đa 1 thông điệp chưa ACK cùng lúc.

## 20. Tóm tắt at-least-once
`autoAck = false` + ACK sau xử lý đảm bảo không mất thông điệp khi worker crash, đổi lại cần thiết kế xử lý idempotent cho các thông điệp `[GIAO LAI]`.

## 21. Kết quả kiểm thử tắt worker thực tế (PT3 & PT4)
- **PT4 – Tắt worker khi nộp 3 bài (`PT4a.png` → `PT4b.png`)**: Khi không bật `Grading.Worker`, gửi 3 bài (`SV001` `priority=1`, `SV002` `priority=2`, `SV003` `priority=3`) qua `POST /api/submissions` → cả 3 đều trả **`HTTP 202 Accepted`** (`1001`, `1002`, `1003`), `rabbitmqctl list_queues` và RabbitMQ Management UI (`http://localhost:15672/#/queues`) cùng ghi nhận `edusubmit.grading.jobs`: **`Ready = 3, Unacked = 0, Total = 3`**. Khi bật lại `Grading.Worker`, cả 3 bài được chấm lần lượt (`score=8`) và hàng đợi về **`Ready = 0, Unacked = 0, Total = 0`**.
- **PT3 – Tắt worker đột ngột giữa chừng (`PT3a.png` → `PT3b.png`)**: Bật `W-CRASH`, nộp bài `1001` (`student=SV-CRASH-120`) → trong lúc `W-CRASH` đang chấm chưa ACK, `rabbitmqctl list_queues` ghi nhận **`Ready = 0, Unacked = 1`**. Sau khi tắt đột ngột `W-CRASH`, RabbitMQ tự động chuyển lại thành **`Ready = 1, Unacked = 0`** (hiển thị trên cả `rabbitmqctl` và RabbitMQ Management UI). Khi bật `W-BACKUP`, worker nhận lại bài với log **`[W-BACKUP] [GIAO LAI] Nhan submission 1001`** và chấm xong **`score=10`**, hàng đợi về **`Ready = 0, Unacked = 0`**.

## 22. Bài tập BT1, BT2, BT3, BT4
- **BT1 (Priority)**: `SubmitAssignmentRequest` và `GradingJobMessage` bổ sung `Priority = 1` mặc định. API kiểm tra giá trị hợp lệ `1..3` (trả `400 Bad Request` nếu ngoài phạm vi hoặc thiếu `answerText`), và `Grading.Worker` in `priority` trong log (`PT4b.png` ghi nhận thực tế `priority=1`, `priority=2`, `priority=3`). *(Lưu ý: Priority trong phạm vi Bài 6 mới truyền dữ liệu và hiển thị log, chưa bật `x-max-priority` trên queue).*
- **BT2 (Chạy nhiều worker song song)**: Hỗ trợ biến môi trường `$env:WORKER_NAME="W1"|"W2"|"W3"` kết hợp `BasicQosAsync(0, 1, false)` (`prefetchCount = 1`) để phân phối công bằng bài nộp giữa nhiều `Grading.Worker`.
- **BT3 (Phân tích HTTP 202, Ready/Unacked & at-least-once)**: Đã trình bày chi tiết ở mục 16, mục 17 và mục 20.
- **BT4 (`Notification.Worker` nghe chung queue)**: Dự án `Notification.Worker` kết nối cùng queue `edusubmit.grading.jobs` để minh họa hiện tượng **competing consumers** (mỗi thông điệp trong một queue chỉ giao cho một consumer, khiến `Notification.Worker` lấy mất một phần bài chấm của `Grading.Worker`). **Giải pháp đề xuất**: dùng **Fanout Exchange** (ví dụ `edusubmit.submissions.fanout`) để phát tán bản sao thông điệp đến hai queue riêng biệt (`edusubmit.grading.jobs` và `edusubmit.notifications`).

## 23. Bảng phá thử TaskQueueDemo

| Thao tác | Dự đoán | Kết quả quan sát / giải thích |
| --- | --- | --- |
| Đặt `autoAck = true`, tắt worker khi đang xử lý | Thông điệp bị mất vì RabbitMQ xóa ngay khi giao. | Theo cơ chế AMQP `autoAck=true`, broker xóa message ngay lúc gửi nên không khôi phục được nếu worker tắt giữa chừng (mã nguồn `TaskProcessor` giữ `autoAck=false` để đảm bảo an toàn). |
| Quên gọi `BasicAckAsync` | Thông điệp kẹt ở trạng thái `Unacked` và được giao lại khi worker tắt. | Quan sát tương đương ở ca `PT3a`: khi worker nhận bài nhưng chưa ACK, queue giữ `Unacked = 1`; ngay khi worker dừng đột ngột, broker chuyển lại `Ready = 1`. |
| Khai báo lại queue `demo.task.queue` với `durable = false` | RabbitMQ báo lỗi xung đột tham số queue. | RabbitMQ từ chối thay đổi thuộc tính `durable` của queue đã tồn tại (`PRECONDITION_FAILED - inequivalent arg 'durable'`). |
| Tắt RabbitMQ rồi chạy `MessageSender` | `MessageSender` không kết nối được và ném ngoại lệ. | Tương đương `PT2`: client ném `BrokerUnreachableException: None of the specified endpoints were reachable` (`SocketException 10061`) vì không có broker lắng nghe tại `localhost:5672`. |

## 24. Bảng phá thử EduSubmit (kèm ảnh minh chứng thực tế)

| Ca phá thử | Thao tác | Dự đoán | Kết quả quan sát thực tế | Giải thích | Ảnh minh chứng |
| --- | --- | --- | --- | --- | --- |
| **PT1** | Gửi `POST /api/submissions` thiếu `answerText`: `{"assignmentId":"ASM-06","studentId":"dtc245200120"}` | API chưa chặn thiếu `answerText` nên vẫn trả `202 Accepted` và đẩy job vào queue; `Grading.Worker` gặp lỗi khi chấm và không ACK, khiến `Unacked = 1`. | API trả **`HTTP 202 Accepted`** (`Location=/api/submissions/1001`, `status="Processing"`); `Grading.Worker` nhận `submission 1001` và ném **`System.ArgumentNullException: Submission 1001 thieu AnswerText, khong the cham diem`** (log `fail`, không ACK); cả `rabbitmqctl list_queues` và RabbitMQ Management UI đều hiển thị `edusubmit.grading.jobs`: **`Ready = 0, Unacked = 1, Total = 1`**. | Do `Submission.Api` chưa validate `AnswerText` ở đầu vào nên thông điệp thiếu dữ liệu vẫn lọt vào queue; khi worker ném ngoại lệ trước `BasicAckAsync`, RabbitMQ giữ thông điệp ở trạng thái `Unacked = 1`. Cần validate dữ liệu ngay tại API và cấu hình DLQ / NACK `requeue=false` cho lỗi dữ liệu ở hệ thống thực tế. | ![PT1](anh/PT1.png) |
| **PT2** | Tắt RabbitMQ (`Stop-Service RabbitMQ`) rồi gửi `POST /api/submissions` | API không kết nối được tới `127.0.0.1:5672`, phát sinh `BrokerUnreachableException` và trả `HTTP 500 Internal Server Error`. | `RabbitMQ` ở trạng thái `Stopped`; `POST /api/submissions` trả **`HTTP 500 Internal Server Error`** kèm **`RabbitMQ.Client.Exceptions.BrokerUnreachableException: None of the specified endpoints were reachable`** → `ConnectFailureException: Connection failed, host 127.0.0.1:5672` → `SocketException (10061)`; terminal `Submission.Api` ghi nhận stack trace tại `RabbitMqPublisher.cs:line 46`, trình duyệt `http://localhost:15672/#/queues` báo `ERR_CONNECTION_REFUSED`. | Khi broker dừng, không có tiến trình nào lắng nghe cổng AMQP `5672` nên `RabbitMqPublisher.GetConnectionAsync` ném `BrokerUnreachableException` không được bắt trong endpoint, ASP.NET Core trả `HTTP 500`. | ![PT2](anh/PT2.png) |
| **PT3 (a & b)** | Bật `W-CRASH`, nộp bài `1001` (`SV-CRASH-120`), tắt đột ngột `W-CRASH` giữa lúc đang chấm trước khi ACK; sau đó bật `W-BACKUP` | Khi đang chấm: `Unacked = 1`; khi tắt `W-CRASH`: chuyển về `Ready = 1`; khi bật `W-BACKUP`: nhận lại bài với cờ `[GIAO LAI]` và chấm xong về `0`. | **PT3a:** Lúc `W-CRASH` nhận bài `1001` chưa ACK, `rabbitmqctl` báo **`Ready = 0, Unacked = 1`**. Sau khi tắt đột ngột `W-CRASH`, cả `rabbitmqctl` và RabbitMQ UI đều hiển thị **`Ready = 1, Unacked = 0, Total = 1`**. **PT3b:** Khi bật `W-BACKUP`, log in **`[W-BACKUP] [GIAO LAI] Nhan submission 1001`** và **`Da cham submission 1001: score=10`**, queue về **`Ready = 0, Unacked = 0`**. | Nhờ `autoAck = false` và chỉ gọi `BasicAckAsync` sau khi chấm xong, RabbitMQ đảm bảo cơ chế **at-least-once**, tự trả message `Unacked` về `Ready` khi consumer ngắt kết nối và gắn cờ `Redelivered = true` (`[GIAO LAI]`). | ![PT3a](anh/PT3a.png)<br>![PT3b](anh/PT3b.png) |
| **PT4 (a & b)** | Không bật `Grading.Worker`, gửi 3 bài `POST /api/submissions` (`SV001`–`SV003`, `priority=1..3`); sau đó bật lại `Grading.Worker` | API vẫn nhận bài (`202 Accepted`), message nằm chờ trong queue (`Ready = 3`); khi bật worker, cả 3 bài được chấm hết (`Ready = 0`). | **PT4a:** Cả 3 request trả **`HTTP 202 Accepted`** (`1001`, `1002`, `1003`); `rabbitmqctl` và RabbitMQ UI đều hiển thị `edusubmit.grading.jobs`: **`Ready = 3, Unacked = 0, Total = 3`**. **PT4b:** Khi bật lại `Grading.Worker`, cả 3 bài được chấm lần lượt (`score=8`) và queue về **`Ready = 0, Unacked = 0, Total = 0`**. | Hàng đợi bền vững (`durable: true`) và message bền vững (`Persistent = true`) tách biệt thời gian sống giữa Producer (`Submission.Api`) và Consumer (`Grading.Worker`), không mất bài khi worker tạm ngưng. | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |

## 25. Ảnh minh chứng chạy đúng (CD1, CD2)

### CD1 – Chạy đúng Phần 2 (`TaskQueueDemo`: `MessageSender` + `TaskProcessor` + RabbitMQ Management UI)
- `MessageSender` gửi 3 công việc (`Demo-1..3`, `Priority=1`) vào `demo.task.queue` (`Ready = 3`), `TaskProcessor` (`W1`, `PrefetchCount=1`) nhận và ACK lần lượt cả 3 công việc; RabbitMQ Management UI (`http://localhost:15672/#/queues`) hiển thị `demo.task.queue`: `Ready = 0, Unacked = 0`.
  ![CD1](anh/CD1.png)

### CD2 – Chạy đúng Phần 3 (`EduSubmit`: `Submission.Api` + `Grading.Worker` + RabbitMQ Management UI)
- `Submission.Api` (`http://localhost:5000`) trả `HTTP 200` cho `GET /`, `HTTP 202 Accepted` kèm `Location=/api/submissions/1001` cho `POST /api/submissions`, `HTTP 200` (`Processing`) cho `GET /api/submissions/1001`; `Grading.Worker` nhận và chấm xong bài `1001` (`score=10`); RabbitMQ Management UI (`http://localhost:15672/#/queues`) hiển thị `edusubmit.grading.jobs`: `Ready = 0, Unacked = 0`.
  ![CD2](anh/CD2.png)

## 26. Những giới hạn còn tồn tại
- `SubmissionStore` lưu trạng thái trong bộ nhớ (`ConcurrentDictionary<int, string>`) nên dữ liệu mất khi khởi động lại `Submission.Api`, và `Grading.Worker` chưa cập nhật ngược trạng thái `"Graded"` về `Submission.Api` (theo đúng phạm vi lưu trữ trong bộ nhớ của Bài 6).
- Trường `Priority` mới dừng ở mức truyền dữ liệu và hiển thị log, chưa cấu hình `x-max-priority` trên RabbitMQ queue.
- Trên máy sinh viên (Windows 11 Home Build `26300.10251`), tính năng Windows `VirtualMachinePlatform` bị kẹt tải qua Windows Update nên môi trường chạy kiểm thử thực tế sử dụng **RabbitMQ Server `4.4.2` + Erlang OTP `29.2` native trên Windows** (cùng giao thức AMQP cổng `5672` và Management UI cổng `15672` tương đương Docker).

## 27. Kết luận

Bài thực hành đã triển khai và kiểm thử thực tế thành công cả hai phần PI 6.2 (`TaskQueueDemo`) và PI 6.3 (`AsyncQueueSubmissionSystem` / EduSubmit) trên RabbitMQ, kiểm chứng đầy đủ cơ chế hàng đợi bất đồng bộ, HTTP 202 Accepted, ACK/NACK, prefetch, at-least-once (`[GIAO LAI]`) và toàn bộ 4 ca phá thử kèm 8 ảnh minh chứng thực tế (`CD1.png`–`PT4b.png`).
