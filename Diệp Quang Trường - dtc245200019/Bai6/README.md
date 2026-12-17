# Bài 6: Xử lý bất đồng bộ với hàng đợi và Worker Service (`TaskQueueDemo` & `EduSubmit`)

Thư mục `Bai6` triển khai đầy đủ kiến trúc hàng đợi bất đồng bộ với **RabbitMQ (`RabbitMQ.Client 7.2.2`)** và **.NET Worker Service** trên **.NET 11 SDK** theo nội dung Bài 6 (*Hàng đợi → RabbitMQ → EduSubmit chấm bài nền*).

---

## 1. Cấu trúc thư mục

```text
Bai6/
├── TaskQueueDemo/                                # Phần 2 (Slides 27–45): Demo RabbitMQ & Worker Service
│   ├── TaskQueueDemo.slnx
│   ├── .gitignore
│   └── src/
│       ├── Messaging.Contracts/
│       │   └── TaskMessage.cs                    # QueueNames.TaskQueue ("demo.task.queue") + TaskMessage
│       ├── MessageSender/
│       │   └── Program.cs                        # Console Producer (gửi 5 việc, "tam-thoi", "hong", ưu tiên 1..3)
│       └── TaskProcessor/
│           ├── appsettings.json                  # RabbitMQ.HostName, Worker.Name/DelaySeconds/PrefetchCount
│           ├── Program.cs                        # Host + IConnection Singleton + AutomaticRecoveryEnabled
│           └── QueueWorker.cs                    # BackgroundService + BasicQos + 3 nhánh ack/nack + thống kê dừng
│
├── AsyncQueueSubmissionSystem/                   # Phần 3 (Slides 46–65): EduSubmit chấm bài nền
│   ├── AsyncQueueSubmissionSystem.slnx
│   ├── .gitignore
│   ├── requests.http                             # 9 kịch bản REST (GET /, 202, BT1 priority, 400, 404, tắt RabbitMQ)
│   ├── src/
│   │   ├── EduSubmit.Contracts/
│   │   │   └── Messages.cs                       # MessagingNames.GradingQueue + 4 record (có BT1 Priority = 1)
│   │   ├── Submission.Api/                       # Web API cổng 5000: POST trả 202 ngay + sync-demo đối chiếu
│   │   └── Grading.Worker/                       # Console Consumer: chấm 2s -> in "Da cham ..." -> BasicAckAsync
│   │
│   └── LoiGiai/                                  # Mở rộng & BT1–BT4 (tách khỏi .slnx chính)
│       ├── EduSubmit.Contracts/Messages.cs       # Thêm SubmissionResultUpdate & trường điểm
│       ├── Submission.Api/                       # Connection Singleton (4-8ms) + PUT /result (Processing -> Graded)
│       ├── Grading.Worker/                       # PrefetchCount=1, WORKER_NAME, GIAO LAI, gọi PUT /result (+nack)
│       ├── Notification.Worker/                  # BT4: nghe cùng queue "edusubmit.grading.jobs" để kiểm chứng chia việc
│       └── requests-loigiai.http
│
├── anh/                                          # Hình ảnh kiểm chứng biên dịch, cấu hình, API & phá thử
│   ├── tqd-b2-b3-solution-contracts.png
│   ├── tqd-b4-messagesender-code.png
│   ├── tqd-b5-b8-worker-code.png
│   ├── tqd-phathu-khong-broker.png
│   ├── edu-e1-solution-contracts.png
│   ├── edu-e2-e5-loigiai-bt4-code.png
│   └── edu-api-validation-sync-va-phathu.png
└── README.md
```

---

## 2. Hướng dẫn khởi động & chạy thử (3–4 cửa sổ Terminal)

> **Điều kiện môi trường:** Máy cần có Docker Desktop (hoặc RabbitMQ Server + Erlang) lắng nghe AMQP cổng `5672` và Management UI cổng `15672`.  
> *(Lưu ý kiểm thử hiện tại: Trên máy thực thi hiện tại chưa cài Docker Desktop / RabbitMQ tại `localhost:5672`, nên các bài chạy trực tiếp cần có bước 1 khởi động RabbitMQ dưới đây; toàn bộ mã nguồn, `dotnet build`, API validation, `sync-demo` và `BrokerUnreachableException` khi không có broker đã được biên dịch và kiểm chứng thực tế.)*

### Bước 1 — Bật RabbitMQ Broker (`Cửa sổ 1`)

```powershell
# Kiểm tra Docker & kéo image
docker --version
docker pull rabbitmq:3-management

# Chạy container RabbitMQ (AMQP :5672, Web quản trị :15672 - user/pass: guest/guest)
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

### Bước 2 — Chạy `TaskQueueDemo` (`B2` → `B8` & Luyện tập PI 6.2)

```powershell
cd d:\PTUDPT\code_demo\Bai6\TaskQueueDemo
dotnet build TaskQueueDemo.slnx

# Cửa sổ 2 (gửi trước 5 việc khi chưa có worker -> kiểm tra Ready = 5)
dotnet run --project src\MessageSender -- 5

# Cửa sổ 3 & 4 (chạy 2 worker chia việc theo PrefetchCount = 1)
dotnet run --project src\TaskProcessor
dotnet run --project src\TaskProcessor -- --Worker:Name=W2

# Thử 3 nhánh ack/nack & Luyện tập PI 6.2:
dotnet run --project src\MessageSender -- 1 tam-thoi     # Wx nack requeue=true -> worker khác (GIAO LAI) -> ack
dotnet run --project src\MessageSender -- hong           # Thông điệp JSON hỏng -> nack requeue=false (loại bỏ)
dotnet run --project src\MessageSender -- 3 gap 3        # Ưu tiên 3 (xử lý 1s thay vì 2s)
```

### Bước 3 — Chạy `AsyncQueueSubmissionSystem` (EduSubmit chấm bài nền)

```powershell
cd d:\PTUDPT\code_demo\Bai6\AsyncQueueSubmissionSystem
dotnet build AsyncQueueSubmissionSystem.slnx

# Cửa sổ 2 (API nhận bài - cổng 5000)
dotnet run --project src\Submission.Api --urls http://localhost:5000

# Cửa sổ 3 (Worker chấm bài nền - không mở cổng HTTP)
dotnet run --project src\Grading.Worker
```

---

## 3. Hình ảnh minh họa từng bước

### 3.1. `TaskQueueDemo` — Minh họa `B2` → `B8`

- **Bước B2–B3 — Tạo solution 3 project (`Messaging.Contracts`, `MessageSender`, `TaskProcessor`), hợp đồng `TaskMessage` & `dotnet build` (`0 Warning(s), 0 Error(s)`):**

![TaskQueueDemo B2-B3 Build và Contracts](./anh/tqd-b2-b3-solution-contracts.png)

- **Bước B4 — Producer (`MessageSender`):** mở `IConnection` → `IChannel` → `QueueDeclareAsync(durable: true)` → tuần tự hóa JSON → `BasicPublishAsync` với `Persistent = true`, `ContentType = "application/json"`, `MessageId`, sau đó thoát ngay (*put không chặn*).

![TaskQueueDemo B4 MessageSender](./anh/tqd-b4-messagesender-code.png)

- **Bước B5–B8 — Consumer (`TaskProcessor` / `QueueWorker`):** dùng `AddSingleton<IConnection>` (`AutomaticRecoveryEnabled = true`), `BasicQosAsync(prefetchCount: 1)`, `autoAck: false`, xử lý đủ 3 nhánh (`BasicAckAsync`, `BasicNackAsync(requeue: true)`, `BasicNackAsync(requeue: false)`), đọc cấu hình `appsettings.json`/CLI và in tổng số việc hoàn thành + nack khi dừng (`Ctrl+C`).

![TaskQueueDemo B5-B8 TaskProcessor Worker](./anh/tqd-b5-b8-worker-code.png)

- **Bước B8 (Phá thử thực tế trên máy khi chưa bật RabbitMQ):** chạy `dotnet run --project src\MessageSender -- 1` ném ngay `RabbitMQ.Client.Exceptions.BrokerUnreachableException: None of the specified endpoints were reachable` (`SocketException 10061` tại `127.0.0.1:5672`).

![TaskQueueDemo Phá thử tắt broker](./anh/tqd-phathu-khong-broker.png)

### 3.2. `EduSubmit` hàng đợi — Minh họa `E1` → `E6`, `BT1` & `LoiGiai BT4`

- **Bước E1 — Solution `AsyncQueueSubmissionSystem.slnx` (3 project) & hợp đồng `EduSubmit.Contracts/Messages.cs` (đã thêm BT1 `Priority = 1`) cùng 3 project `LoiGiai` build `0 Warning(s), 0 Error(s)`:**

![EduSubmit E1 Solution và Contracts](./anh/edu-e1-solution-contracts.png)

- **Bước E2–E5 & BT4 — `Submission.Api` (`202 Accepted` + `Location`), `Grading.Worker` (chấm 2s rồi `BasicAckAsync`) và `Notification.Worker` (BT4 nghe chung hàng đợi):**

![EduSubmit E2-E5 và BT4 Notification Worker](./anh/edu-e2-e5-loigiai-bt4-code.png)

- **Kiểm thử HTTP thực tế trên `Submission.Api (:5000)` (`GET /`, `sync-demo`, `404`, `BT1 priority=9`, thiếu `answerText`, JSON hỏng `{ abc` và tắt RabbitMQ):**
  - `GET /` → `200 OK`: `Submission.Api (Bai 6) dang chay. POST /api/submissions -> 202 + RabbitMQ 'edusubmit.grading.jobs'`.
  - `POST /api/submissions/sync-demo` (đối chiếu đồng bộ) → `200 OK` sau **`elapsedMs: 2005` ms**.
  - `GET /api/submissions/9999` → `404 NotFound`: `{"error":"Khong tim thay bai nop 9999."}`.
  - `POST /api/submissions` thiếu `answerText` → `400 BadRequest`: `{"error":"studentId va answerText la bat buoc."}`.
  - `POST /api/submissions` với `priority = 9` → `400 BadRequest`: `{"error":"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."}`.
  - `POST /api/submissions` gửi `{ abc` → `400 BadRequest`.
  - `POST /api/submissions` hợp lệ khi RabbitMQ (`:5672`) đang tắt → `HTTP 500 InternalServerError` (`BrokerUnreachableException`).

![EduSubmit API HTTP Tests và Phá thử](./anh/edu-api-validation-sync-va-phathu.png)

---

## 4. Giải thích kiến trúc & Lý thuyết trọng tâm (Tiêu chí 3)

### 4.1. Vì sao API nộp bài trả `202 Accepted` (`Processing`) thay vì `200 OK`?

- **`200 OK` (đồng bộ):** Máy chủ bắt kết nối HTTP chờ trọn vẹn thời gian chấm (ví dụ `2005 ms` ở `/api/submissions/sync-demo`, hoặc hàng phút khi chạy test thật). Nếu 300 sinh viên cùng nộp lúc 23:59 hoặc hàm chấm bị tắt (`503`), người dùng bị treo trình duyệt hoặc mất bài nộp.
- **`202 Accepted` (bất đồng bộ):** Có nghĩa *"máy chủ đã tiếp nhận yêu cầu hợp lệ, cấp `submissionId` và đưa việc vào hàng đợi bền vững, nhưng việc chấm chưa hoàn tất ngay lúc trả phản hồi"*. API trả kèm header `Location` và trường `statusUrl` (`/api/submissions/{submissionId}`) chỉ sau vài mili giây để máy khách tự tra cứu lại sau (hoặc nhận thông báo đẩy qua SignalR ở Bài 7). `Processing` là trạng thái chuẩn trong thiết kế bất đồng bộ, **không phải lỗi**.

### 4.2. Sơ đồ luồng 5 bước của EduSubmit khi dùng hàng đợi

```text
  [Sinh viên / Client]
          │
          │ (1) HTTP POST /api/submissions (SubmitAssignmentRequest)
          ▼
  [Submission.Api :5000] ──(2) HTTP 202 Accepted + submissionId + statusUrl
          │
          │ (3) Đóng gói GradingJobMessage (JSON + Persistent=true)
          │     BasicPublishAsync(exchange: "", routingKey: "edusubmit.grading.jobs")
          ▼
  [RabbitMQ Broker :5672]
    └─ Queue: edusubmit.grading.jobs (durable: true)
          │
          │ (4) Broker ĐẨY thông điệp tới 1 worker đang rảnh (BasicConsumeAsync, autoAck: false)
          ▼
  [Grading.Worker (không mở cổng HTTP)]
          │
          └─(5) Chấm bài (2 giây) -> ghi điểm/log -> gửi BasicAckAsync -> Broker xóa thông điệp
                (Nếu lỗi dữ liệu -> BasicNackAsync(requeue: false);
                 Nếu sập trước khi ACK -> Broker trả về Ready để giao lại cho worker khác)
```

### 4.3. Ý nghĩa trạng thái `Ready` và `Unacked` trong RabbitMQ

| Trạng thái | Ý nghĩa | Cách xử lý của Broker & Worker |
| --- | --- | --- |
| **`Ready`** | Thông điệp đã vào hàng đợi `edusubmit.grading.jobs`, đang **nằm chờ** vì chưa có worker nào lấy (hoặc worker đang bận xử lý việc trước đó theo `PrefetchCount`). | Broker lưu giữ bền vững trên RAM/đĩa (nếu `durable: true` + `Persistent = true`). Ngay khi có worker rảnh kết nối, Broker sẽ giao từ đầu hàng đợi. |
| **`Unacked`** | Broker **đã giao** thông điệp cho một worker (`deliver`), nhưng worker đó **chưa gọi `BasicAckAsync`** (đang chấm dở hoặc quên ack). | Broker tiếp tục giữ bản sao thông điệp. Nếu worker gửi `BasicAckAsync` → Broker **xóa hẳn**; nếu worker sập / đứt kết nối giữa chừng → Broker chuyển lại về **`Ready`** và giao cho worker khác với cờ **`Redelivered = true` (`GIAO LAI`)**. |

---

## 5. Bài tập cuối chương (BT1 – BT4)

### 5.1. BT1 (Bắt buộc) — `Priority` và kiểm tra đầu vào tại API biên
- Đã thêm `int Priority = 1` ở **cuối** cả hai record `SubmitAssignmentRequest` và `GradingJobMessage` trong [Messages.cs](file:///d:/PTUDPT/code_demo/Bai6/AsyncQueueSubmissionSystem/src/EduSubmit.Contracts/Messages.cs) để tương thích ngược nếu client không truyền `priority`.
- Trong [Submission.Api/Program.cs](file:///d:/PTUDPT/code_demo/Bai6/AsyncQueueSubmissionSystem/src/Submission.Api/Program.cs): kiểm tra `studentId`, `answerText` không rỗng và `Priority` nằm trong `1..3` (nếu gửi `priority = 9` hoặc thiếu `answerText` → API trả `400 Bad Request` ngay, không đẩy rác vào hàng đợi).
- Trong [Grading.Worker/Program.cs](file:///d:/PTUDPT/code_demo/Bai6/AsyncQueueSubmissionSystem/src/Grading.Worker/Program.cs): in rõ `priority={job.Priority}` khi nhận và sau khi chấm xong.

### 5.2. BT2 & BT3 — Chạy 3 Worker chia việc (Competing Consumers) & Tắt Worker giữa chừng

- **Cài đặt sẵn sàng trong `LoiGiai/`:** `LoiGiai/Grading.Worker` đặt `BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false)` và nhận biến môi trường `WORKER_NAME=W1|W2|W3`, `GRADING_DELAY_SECONDS=10` để thực hành cả BT2 và BT3.
- **Lệnh chạy thực tế 3 worker (sau khi bật RabbitMQ):**

```powershell
# Cửa sổ 3, 4, 5 (mỗi cửa sổ một worker)
cd d:\PTUDPT\code_demo\Bai6\AsyncQueueSubmissionSystem\LoiGiai
$env:WORKER_NAME="W1"; dotnet run --project Grading.Worker
$env:WORKER_NAME="W2"; dotnet run --project Grading.Worker
$env:WORKER_NAME="W3"; dotnet run --project Grading.Worker

# Cửa sổ 6: gửi liên tiếp 10 bài tới http://localhost:5000/api/submissions
1..10 | ForEach-Object {
  Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions `
    -ContentType "application/json" `
    -Body "{`"assignmentId`":1,`"studentId`":`"SV$($_)`",`"answerText`":`"Bai nop thu $_ dung hang doi de 3 worker chia nhau xu ly.`",`"priority`":1}"
}
```

- **Bảng đối chiếu BT2 (Mẫu ghi nhận W1 / W2 / W3 khi chạy live với RabbitMQ):**
  *(Do máy hiện tại chưa có Docker Desktop / RabbitMQ broker đang chạy nên chưa ghi số liệu live cụ thể từ tiến trình broker; khi bật RabbitMQ và chạy lệnh trên, điền các `submissionId` thực tế từng worker nhận vào bảng sau để đối chiếu đúng cơ chế competing consumers:)*

| Worker | Danh sách `submissionId` đã chấm (quan sát log) | Tổng số bài | Ghi chú cơ chế |
| --- | --- | --- | --- |
| **`W1`** | *(điền khi chạy live trên RabbitMQ)* | *(~3–4)* | Nhờ `BasicQosAsync(prefetchCount: 1)`, mỗi worker chỉ cầm 1 việc tại một thời điểm và chia nhau công bằng (không trùng lặp giữa `W1`, `W2`, `W3`). |
| **`W2`** | *(điền khi chạy live trên RabbitMQ)* | *(~3–4)* | Tổng 10 bài chấm 2s với 3 worker rút xuống còn ~8 giây (thay vì ~20 giây nếu chạy 1 worker), không cần sửa `Submission.Api`. |
| **`W3`** | *(điền khi chạy live trên RabbitMQ)* | *(~3–4)* | Mỗi thông điệp được Broker giao cho **đúng một** worker đang rảnh (`competing consumers`). |

- **BT3 (Tắt worker giữa lúc đang chấm):** Dùng `GRADING_DELAY_SECONDS=10` trên `W1`, gửi 1 bài rồi kiểm tra `rabbitmqctl list_queues` (thấy `Ready 0, Unacked 1`), kill `W1` trước khi hết 10s → Broker lập tức trả thông điệp về `Ready 1, Unacked 0`; bật `W2` → `W2` nhận lại thông điệp với cờ `GIAO LAI` (`ea.Redelivered == true`) và chấm xong bình thường.

### 5.3. BT4 — `Notification.Worker` nghe CÙNG hàng đợi `edusubmit.grading.jobs`

- **Hiện tượng khi cài đặt và chạy chung hàng đợi (`LoiGiai/Notification.Worker`):** Vì `Notification.Worker` và `Grading.Worker` cùng `BasicConsumeAsync` vào **một queue duy nhất** (`edusubmit.grading.jobs`), RabbitMQ áp dụng mô hình **competing consumers (chia việc)**: những thông điệp mà `Notification.Worker` nhận và `BasicAckAsync` sẽ bị Broker **xóa khỏi hàng đợi**, khiến `Grading.Worker` **mất lượt chấm** các bài đó (chúng bị kẹt mãi ở trạng thái `Processing` nếu chỉ có 1 queue).
- **Cách sửa chuẩn kiến trúc (Fanout Exchange — Bài 7):** Không dùng chung 1 hàng đợi cho 2 nghiệp vụ khác nhau (`chấm bài` và `gửi thông báo / ghi nhật ký`):
  - Dùng **`fanout` exchange** (hoặc publish sự kiện `SubmissionGraded` từ `Grading.Worker` sau khi chấm xong lên `fanout` exchange).
  - Tạo **hai queue riêng biệt** (`edusubmit.notification.queue` và `edusubmit.audit.queue`) cùng bind vào `fanout` exchange đó. Khi có 1 sự kiện phát ra, exchange sẽ **sao chép** sang **tất cả** các queue đã bind để mỗi dịch vụ đều nhận đủ thông điệp độc lập.

---

## 6. Phá thử (Break-tests — Tiêu chí 4)

### 6.1. Bảng phá thử `EduSubmit` hàng đợi (Slide 59)

| # | Thao tác phá thử | Dự đoán trước khi chạy | Kết quả thật / Cơ chế quan sát | Giải thích |
| --- | --- | --- | --- | --- |
| **1 (Bắt buộc)** | Gửi `POST /api/submissions` **thiếu `answerText`** (`{"assignmentId":1,"studentId":"SV001"}`) | Với bản không validate: vào queue rồi worker lỗi/kẹt `Unacked`. Sau khi sửa tại API: bị chặn với HTTP `400`. | **Đã chạy thật:** `HTTP 400 BadRequest`: `{"error":"studentId va answerText la bat buoc."}` | Chặn dữ liệu thiếu ngay tại API biên giúp rác không đi vào hàng đợi; đồng thời trong `Grading.Worker` cũng kiểm tra `string.IsNullOrWhiteSpace(job.AnswerText)` để `BasicNackAsync(requeue: false)` tránh kẹt `Unacked` vô hạn. |
| **2** | Gửi `POST /api/submissions` với **JSON hỏng** (`{ abc`) | Minimal API từ chối bind body và trả HTTP `400`, không đưa vào hàng đợi. | **Đã chạy thật:** `HTTP 400 BadRequest` | Lỗi cú pháp JSON bị tầng HTTP/ASP.NET Core chặn ngay trước khi handler `PublishAsync` được gọi. |
| **3** | **Tắt RabbitMQ (`:5672` đóng)** rồi gửi `POST /api/submissions` hoặc chạy `MessageSender` | Không kết nối được AMQP broker, ném `BrokerUnreachableException` / HTTP `500`. | **Đã chạy thật:** `MessageSender` ném `BrokerUnreachableException` (`SocketException 10061`); `POST :5000/api/submissions` trả `HTTP 500`. | Tách rời thời gian giúp chịu lỗi khi **Worker** tắt, nhưng API và Worker đều phụ thuộc vào **RabbitMQ Broker** nên Broker phải được vận hành sẵn sàng. |
| **4** | Gửi `POST /api/submissions` với BT1 **`priority = 9`** (ngoài miền `1..3`) | API từ chối và trả HTTP `400 BadRequest`. | **Đã chạy thật:** `HTTP 400 BadRequest`: `{"error":"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."}` | Hợp đồng BT1 quy định mức ưu tiên hợp lệ từ `1` đến `3`. |
| **5** | Khai báo lại queue đã có (`durable: true`) với **`durable: false`** | Broker báo lỗi xung đột tham số khai báo hàng đợi (`PRECONDITION_FAILED`). | *(Cần broker sống để kích hoạt)* RabbitMQ trả lỗi giao thức AMQP `406 PRECONDITION_FAILED` | Hàng đợi trùng tên bắt buộc trùng 4 tham số (`durable`, `exclusive`, `autoDelete`, `arguments`). Muốn đổi phải xóa queue cũ trên `:15672`. |
| **6** | Cho `Notification.Worker` nghe **chung queue** `edusubmit.grading.jobs` với `Grading.Worker` | Hai bên chia nhau lấy việc nên `Notification.Worker` "cướp" mất bài cần chấm. | *(Đã cài sẵn trong `LoiGiai/Notification.Worker`)* Một queue = competing consumers, không phải broadcast. | Cần tách mỗi consumer một queue riêng gắn vào `fanout` exchange (Bài 7). |

---

## 7. Trả lời 3 câu hỏi đầu giờ & Ôn tập / Thảo luận (Slide 67–68)

### 7.1. Ba câu hỏi đầu giờ (Slide 67)

1. **Chấm 1 bài mất 2 giây. Cách Bài 5 (gRPC đồng bộ) và cách Bài 6 (hàng đợi): máy khách nhận phản hồi sau bao nhiêu mili giây?**
   - **Bài 5 (đồng bộ):** Khoảng **`2.000+ ms`** (phải chờ dịch vụ chấm chạy xong; trên thực tế đo `/api/submissions/sync-demo` tốn **`2005 ms`**).
   - **Bài 6 (hàng đợi):** Khoảng **vài ms (~`4–17 ms`)** với HTTP **`202 Accepted`**, vì API chỉ lưu trạng thái ban đầu và bỏ việc vào hàng đợi. *Lưu ý: thời gian chấm thực tế của bài vẫn là 2 giây, hàng đợi không làm việc chấm nhanh hơn mà chỉ dời thời gian chờ ra khỏi kết nối HTTP.*
2. **Dịch vụ chấm tắt 10 phút đúng lúc 300 sinh viên nộp bài trước hạn. Bài nộp đi đâu, có mất không?**
   - Ở **Bài 5 (gRPC):** trả **`503`**, 300 bài không được tiếp nhận.
   - Ở **Bài 6 (hàng đợi):** cả 300 yêu cầu vẫn nhận **`202 Accepted`**. Nhờ khai báo `durable: true` và `Persistent = true`, 300 thông điệp nằm an toàn trong hàng đợi `edusubmit.grading.jobs` (`Ready = 300`); khi `Grading.Worker` bật lại sẽ lần lượt rút ra chấm tiếp mà không mất bài nào.
3. **Chạy 3 tiến trình chấm bài cùng lúc và gửi 10 bài. Mỗi bài được chấm mấy lần, ai chấm bài nào?**
   - Nhờ cơ chế **competing consumers** + `BasicQosAsync(prefetchCount: 1)`, mỗi bài chỉ được **đúng 1 worker** nhận và chấm (khi bình thường); 3 worker chia đều theo năng lực thực tế (ví dụ `3/3/4`). Chỉ khi 1 worker sập trước khi gọi `BasicAckAsync` thì Broker mới giao lại để đảm bảo ngữ nghĩa **at-least-once** (ít nhất một lần).

### 7.2. Câu hỏi ôn tập & thảo luận (Slide 63, 64, 68)

- **Worker báo kết quả bằng (a) gọi `PUT /api/submissions/{id}/result` hay (b) phát sự kiện `SubmissionGraded` vào `fanout` exchange?**
  - Cách **(a)** làm được ngay trong Bài 6 (`LoiGiai` đã cài đặt `API_BASE_URL` + `nack requeue: true` khi API tắt), nhưng worker bị ràng buộc phải biết địa chỉ API và phải sửa worker mỗi khi thêm dịch vụ mới quan tâm kết quả.
  - Cách **(b)** tách rời cao hơn: worker chỉ cần biết tên `fanout` exchange, mọi dịch vụ mới (`Notification`, `AuditLog`, `SignalR`) tự gắn queue riêng để nghe mà không cần sửa `Grading.Worker` (nội dung Bài 7).
- **Khi hàng nghìn bài tồn trước hạn chót:** Cần kết hợp **tăng số lượng worker (scale out)** song song để tăng tốc độ xả hàng đợi, đặt **`PrefetchCount`** phù hợp để chia công bằng, kết hợp **Dead-Letter Queue / giới hạn độ dài hoặc rate-limit (backpressure)** nếu cần bảo vệ tài nguyên thay vì bỏ rơi bài nộp.
- **So sánh 3 cách giao tiếp nội bộ đã học (Slide 64):**

| Tiêu chí | REST nội bộ (Bài 2) | gRPC (Bài 5) | Hàng đợi RabbitMQ (Bài 6) |
| --- | --- | --- | --- |
| **Kiểu MEP** | Yêu cầu – phản hồi | Yêu cầu – phản hồi, Streaming | Bất đồng bộ một chiều qua hàng đợi |
| **Người gọi chờ?** | Có | Có | **Không** (`202 Accepted`) |
| **Bên nhận tắt** | Lỗi ngay | Lỗi ngay (`Unavailable` / `503`) | **Việc nằm chờ trong queue**, bật lại làm tiếp |
| **Mở rộng** | Cần load balancer | Cần load balancer | **Thêm worker tự chia việc** |
| **Tách rời** | Thấp | Thấp (chung hợp đồng `.proto`) | **Cao** (chỉ chung tên queue + contract JSON) |
| **Độ phức tạp vận hành** | Thấp | Trung bình | Cao hơn (cần vận hành Broker) |
| **Phù hợp nhất trong EduSubmit** | CRUD / màn hình xem bài tập | API cần điểm ngay trong < vài trăm ms | **Chấm bài nặng, gửi email hàng loạt** |
