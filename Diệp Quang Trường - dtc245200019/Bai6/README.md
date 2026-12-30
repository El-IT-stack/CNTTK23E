# Bài 6: Xử lý bất đồng bộ với hàng đợi và Worker Service (`TaskQueueDemo` & `EduSubmit`)

Thư mục `Bai6` triển khai đầy đủ kiến trúc hàng đợi bất đồng bộ với **RabbitMQ (`RabbitMQ.Client 7.2.2`)** và **.NET Worker Service** trên **.NET 11 SDK**, đã chạy kiểm chứng trực tiếp với **RabbitMQ 4.4.2 (AMQP `:5672`, Management UI `http://localhost:15672`)** tại commit `40ae3e64`.

---

## 1. Cấu trúc thư mục

```text
Bai6/
├── .gitignore                                    # Loại trừ bin/, obj/, .vs/ theo chuẩn .NET
├── TaskQueueDemo/                                # Phần 2: Demo RabbitMQ & Worker Service
│   ├── TaskQueueDemo.slnx
│   ├── .gitignore
│   └── src/
│       ├── Messaging.Contracts/
│       │   └── TaskMessage.cs                    # QueueNames.TaskQueue ("demo.task.queue") + TaskMessage
│       ├── MessageSender/
│       │   └── Program.cs                        # Console Producer (gửi N việc, "tam-thoi", "hong", ưu tiên 1..3)
│       └── TaskProcessor/
│           ├── appsettings.json                  # RabbitMQ.HostName, Worker.Name/DelaySeconds/PrefetchCount
│           ├── Program.cs                        # Host + IConnection Singleton + AutomaticRecoveryEnabled
│           └── QueueWorker.cs                    # BackgroundService + BasicQos + 3 nhánh ack/nack + thống kê dừng
│
├── AsyncQueueSubmissionSystem/                   # Phần 3: EduSubmit chấm bài nền
│   ├── AsyncQueueSubmissionSystem.slnx
│   ├── .gitignore
│   ├── requests.http                             # 10 kịch bản REST kèm dòng # Mong đợi chi tiết
│   ├── src/
│   │   ├── EduSubmit.Contracts/
│   │   │   └── Messages.cs                       # MessagingNames.GradingQueue + 4 record (có BT1 Priority = 1)
│   │   ├── Submission.Api/                       # Web API cổng 5000: POST trả 202 ngay + /sync-demo đối chiếu
│   │   └── Grading.Worker/                       # Console Consumer: chấm 2s -> in "Da cham ..." -> BasicAckAsync
│   │
│   └── LoiGiai/                                  # Mở rộng & BT1–BT4 (tách khỏi .slnx chính)
│       ├── EduSubmit.Contracts/Messages.cs       # Thêm SubmissionResultUpdate
│       ├── Submission.Api/                       # Connection Singleton + PUT /result (Processing -> Graded)
│       ├── Grading.Worker/                       # PrefetchCount=1, WORKER_NAME, GIAO LAI, gọi PUT /result (+nack)
│       ├── Notification.Worker/                  # BT4: nghe cùng queue "edusubmit.grading.jobs"
│       └── requests-loigiai.http
│
├── anh/                                          # Ảnh minh chứng chạy thật (≤ 1 MB)
│   ├── CD1.png                                   # TaskQueueDemo: MessageSender, 2 Worker & 15672 UI (Ready 5 -> 0)
│   ├── CD2.png                                   # EduSubmit: Submission.Api 202, Grading.Worker & 15672 UI (Unacked 2 -> 0)
│   ├── PT1.png                                   # Phá thử 1: Thiếu answerText -> 202, Worker lỗi, Unacked 1
│   ├── PT2.png                                   # Phá thử 2: Tắt RabbitMQ -> POST trả 500 BrokerUnreachableException
│   ├── PT3a.png                                  # Phá thử 3a: Tắt W1 giữa lúc chấm -> Unacked 1 trả về Ready 1
│   ├── PT3b.png                                  # Phá thử 3b: Bật W2 -> nhận lại GIAO LAI, chấm xong -> Ready 0
│   ├── PT4a.png                                  # Phá thử 4a: Tắt worker, nộp 3 bài -> 202 Accepted, Ready = 3
│   ├── PT4b.png                                  # Phá thử 4b: Bật lại worker -> chấm hết 3 bài tồn, Ready = 0
│   ├── BT2-3workers.png                          # Nâng cao BT2: 3 worker (W1/W2/W3) chia 10 bài (4/3/3)
│   └── BT4-notification.png                      # Nâng cao BT4: Notification.Worker tranh việc trên cùng queue
└── README.md
```

---

## 2. Hướng dẫn chạy kiểm chứng (3–4 cửa sổ Terminal)

### Bước 1 — Bật RabbitMQ (`Cửa sổ 1`)
```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
# Trang quản trị: http://localhost:15672 (guest / guest)
```

### Bước 2 — Chạy `TaskQueueDemo` (`CD1`)
```powershell
cd "d:\PTUDPT\repo_CNTTK23E\Diệp Quang Trường - dtc245200019\Bai6\TaskQueueDemo"
dotnet build TaskQueueDemo.slnx
dotnet run --project src\MessageSender -- 5
dotnet run --project src\TaskProcessor
dotnet run --project src\TaskProcessor -- --Worker:Name=W2
```

### Bước 3 — Chạy `AsyncQueueSubmissionSystem` (`CD2`)
```powershell
cd "d:\PTUDPT\repo_CNTTK23E\Diệp Quang Trường - dtc245200019\Bai6\AsyncQueueSubmissionSystem"
dotnet build AsyncQueueSubmissionSystem.slnx
dotnet run --project src\Submission.Api --urls http://localhost:5000
dotnet run --project src\Grading.Worker
```

---

## 3. Ảnh minh chứng chạy đúng (`CD1`, `CD2`)

- **CD1 — `TaskQueueDemo` chạy thật:** `MessageSender` đưa 5 việc vào `demo.task.queue` (`Ready = 5`, `durable = true`), 2 worker `W1` & `W2` (`TaskProcessor`) chia việc theo `PrefetchCount = 1` và xử lý đủ 3 nhánh (`ack`, `nack requeue=true` cho `tam-thoi`, `nack requeue=false` cho `hong`) đưa hàng đợi về `0 / 0`.

![CD1 - TaskQueueDemo chạy thật và tab Queues trên RabbitMQ 15672](anh/CD1.png)

- **CD2 — `EduSubmit` chạy thật (`Submission.Api :5000` + `Grading.Worker` + RabbitMQ `15672`):** `POST /api/submissions` trả `HTTP 202 Accepted` trong `7–105 ms` (BT1 `priority=9` bị chặn `HTTP 400`); `Grading.Worker` rút từng bài (`#1001` 10 điểm, `#1002` 8 điểm, `Unacked 2 -> 0` trên giao diện `http://localhost:15672/#/queues`).

![CD2 - EduSubmit API 202, Grading.Worker và tab Queues trên RabbitMQ 15672](anh/CD2.png)

---

## 4. Trả lời 3 câu hỏi giải thích trọng tâm (Tiêu chí 3)

### Câu 1: Vì sao API nộp bài trả `202 Accepted` (`Processing`) thay vì `200 OK`?
- **`200 OK` (đồng bộ):** Kết nối HTTP bị giữ mở trong suốt thời gian chấm (đo thật trên `/api/submissions/sync-demo` mất **`2005 ms`** cho một bài 2 giây; thực tế chấm nhiều test case có thể mất hàng phút). Nếu 300 sinh viên nộp dồn lúc 23:59 hoặc dịch vụ chấm tắt (`503`), API bị nghẽn luồng chính và làm rơi bài nộp.
- **`202 Accepted` (bất đồng bộ):** Nghĩa là *"API đã tiếp nhận yêu cầu hợp lệ, cấp `submissionId` và đẩy việc vào hàng đợi `edusubmit.grading.jobs` bền vững, còn việc chấm sẽ chạy nền sau"*. API phản hồi chỉ sau **`3–14 ms`** kèm header `Location` và `statusUrl` (`/api/submissions/{submissionId}`) để máy khách tra cứu lại; `Processing` là trạng thái chuẩn trong thiết kế bất đồng bộ.

### Câu 2: Vẽ sơ đồ luồng 5 bước của `EduSubmit` khi dùng hàng đợi
```text
  [Sinh viên / REST Client]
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
          │ (4) Broker ĐẨY thông điệp cho 1 worker rảnh (BasicConsumeAsync, autoAck: false)
          ▼
  [Grading.Worker (không mở cổng HTTP)]
          │
          └─(5) Chấm bài (2s) -> in "Da cham submission ..." -> BasicAckAsync -> Broker xóa thông điệp
                (Nếu worker sập trước ACK -> Broker trả thông điệp từ Unacked về Ready để giao lại)
```

### Câu 3: Ý nghĩa của `Ready` và `Unacked` trong RabbitMQ (`http://localhost:15672`)
| Trạng thái | Ý nghĩa thực tế | Diễn biến trên hàng đợi `edusubmit.grading.jobs` |
| --- | --- | --- |
| **`Ready`** | Thông điệp đang **nằm chờ trong hàng đợi**, chưa có worker nào lấy ra xử lý. | Khi tắt worker và nộp 3 bài (**PT4a**), cột `Ready = 3`, `Unacked = 0`. Khi bật worker lại (**PT4b**), worker rút dần để chấm đến khi `Ready = 0`. |
| **`Unacked`** | Broker **đã giao** thông điệp cho một worker (`deliver`), nhưng worker đó **chưa gọi `BasicAckAsync`**. | Khi worker đang chấm dở bị tắt (**PT3a**), `Unacked = 1` quay ngược về `Ready = 1` để giao cho worker khác (`GIAO LAI`). Nếu code worker ném ngoại lệ trước `BasicAckAsync` (**PT1**), thông điệp bị kẹt ở `Unacked = 1`. |

---

## 5. Bảng phá thử có ảnh minh chứng (`PT1` – `PT4`, Tiêu chí 2)

| Ca | Thao tác phá thử | Dự đoán trước khi chạy | Kết quả thật quan sát được | Giải thích | Ảnh minh chứng |
| --- | --- | --- | --- | --- | --- |
| **PT1** | Gửi `POST /api/submissions` **thiếu `answerText`** (`{"assignmentId":1,"studentId":"SV001"}`) | API nhận vào hàng đợi (`202`), worker giải mã ra `AnswerText == null` và văng lỗi trước `BasicAckAsync` khiến `Unacked = 1`. | API trả **`HTTP 202 Accepted`** (`submissionId: 1007`, `14 ms`); Worker log **`[LOI W1] NullReferenceException... -> chua gui BasicAck`**; RabbitMQ giữ **`Ready 0, Unacked 1`**. *(Bản sửa lỗi `LoiGiai` đã chặn ở cửa vào trả `HTTP 400`).* | Không kiểm tra đầu vào ở API biên và lỗi phát sinh trước `BasicAckAsync` làm thông điệp kẹt lại ở trạng thái `Unacked`. | ![PT1](anh/PT1.png) |
| **PT2** | **Tắt RabbitMQ (`rabbitmqctl stop`, đóng `:5672`)** rồi gọi `POST /api/submissions` | API không thể mở kết nối AMQP tới broker và trả lỗi `HTTP 500 BrokerUnreachableException`. | Cổng `5672` kiểm tra trả `False`; `POST /api/submissions` trả **`HTTP 500 Internal Server Error`**, log Kestrel ghi rõ **`RabbitMQ.Client.Exceptions.BrokerUnreachableException`**. | Hàng đợi giúp tách rời thời gian với Worker, nhưng cả API và Worker đều phụ thuộc trực tiếp vào Broker nên Broker phải luôn hoạt động. | ![PT2](anh/PT2.png) |
| **PT3** | **Tắt `W1` giữa lúc đang chấm (`delay = 12s`)**, kiểm tra queue rồi **bật `W2`** | Khi `W1` đang giữ chưa ACK (`Unacked = 1`) mà bị tắt, Broker trả thông điệp về `Ready = 1`; khi bật `W2`, `W2` nhận lại với cờ `GIAO LAI`. | Lúc `W1` bị kill khi đang giữ `#1006` (`0 / 1`), queue chuyển ngay về **`Ready 1, Unacked 0`** (`PT3a`); khi bật `W2`, log in **`[W2] Nhan #1006 (priority=1), GIAO LAI, cham 2s...`** và queue về **`0 / 0`** (`PT3b`). | Nhờ `autoAck: false`, RabbitMQ chỉ xóa thông điệp khi nhận `BasicAckAsync`; kết nối TCP đứt làm Broker giao lại (ngữ nghĩa *at-least-once*). | ![PT3a](anh/PT3a.png)<br>![PT3b](anh/PT3b.png) |
| **PT4** | **Tắt hoàn toàn Worker**, gửi **3 bài nộp**, xem queue rồi **bật lại Worker** | API vẫn trả `202` cho cả 3 bài (`Ready = 3`), không mất bài; khi bật worker thì lần lượt chấm hết 3 bài (`Ready = 0`). | 3 lần `POST` đều trả **`HTTP 202 Accepted` (`3–5 ms`)**, queue giữ **`Ready 3, Unacked 0`** (`PT4a`); khi bật Worker lại, hệ thống chấm lần lượt `#1003`, `#1004`, `#1005` và queue về **`Ready 0, Unacked 0`** (`PT4b`). | Minh họa **tách rời thời gian** (*temporal decoupling*): `durable: true` + `Persistent = true` bảo toàn toàn bộ việc chờ khi worker tạm ngừng. | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |

---

## 6. Bài tập cuối chương (BT1 – BT4 & Điểm cộng nâng cao)

### 6.1. BT1 (Bắt buộc) — Thêm `Priority` và kiểm tra đầu vào
- Đã thêm `int Priority = 1` vào cuối `SubmitAssignmentRequest` và `GradingJobMessage` trong [Messages.cs](AsyncQueueSubmissionSystem/src/EduSubmit.Contracts/Messages.cs) để tương thích ngược.
- `Submission.Api` kiểm tra `Priority` phải trong `1..3` (gửi `priority = 9` trả **`HTTP 400 Bad Request`**, đã chứng minh trong `CD2.png` và `requests.http` ca #3, #4). `Grading.Worker` in đầy đủ `priority=...` khi nhận và sau khi chấm.

### 6.2. BT2 (Nâng cao) — Chạy 3 `Grading.Worker` (`W1/W2/W3`, `Prefetch = 1`) chia 10 bài thật (`LoiGiai`)
Thử nghiệm chạy đồng thời 3 tiến trình `LoiGiai/Grading.Worker` (`W1`, `W2`, `W3`) với `BasicQosAsync(prefetchCount: 1)` và gửi 10 bài nộp (`1001` → `1010`), kết quả **10 bài được chia đều `4 / 3 / 3`, không trùng bài nào**:

| Worker | Các `submissionId` đã chấm (log thật `BT2-3workers.png`) | Số bài | Thời gian hoàn tất |
| --- | --- | :---: | --- |
| **`W1`** | `1001`, `1004`, `1007`, `1010` | **4** | ~8 giây (4 lượt × 2s) |
| **`W2`** | `1003`, `1006`, `1009` | **3** | ~6 giây (3 lượt × 2s) |
| **`W3`** | `1002`, `1005`, `1008` | **3** | ~6 giây (3 lượt × 2s) |
| **Tổng** | **Đủ 10/10 bài (`1001..1010`), 0 bài trùng** | **10** | Hoàn tất toàn bộ ~8s (thay vì 20s với 1 worker) |

- Ngoài ra `LoiGiai/Submission.Api` bổ sung `IConnection` singleton và endpoint `PUT /api/submissions/{id}/result` cập nhật trạng thái thực tế từ `"Processing"` sang `"Graded"` (`GET /api/submissions/1001 -> {"submissionId":1001,"status":"Graded","score":8,"gradedBy":"W1"}`).

![LoiGiai BT2 - 3 Worker W1 W2 W3 chia 10 bài](anh/BT2-3workers.png)

### 6.3. BT4 (Nâng cao) — `Notification.Worker` nghe CÙNG hàng đợi `edusubmit.grading.jobs`
- **Hiện tượng quan sát được khi chạy thật (`BT4-notification.png`):** Khi bật `LoiGiai/Grading.Worker` (`W1`) và `LoiGiai/Notification.Worker` cùng `BasicConsumeAsync` trên một hàng đợi `edusubmit.grading.jobs` rồi gửi 4 bài (`1011..1014`):
  - `Notification.Worker` đã **lấy mất 3 bài (`1011`, `1013`, `1014`)** chỉ để ghi log rồi `BasicAckAsync` (xóa khỏi hàng đợi).
  - `Grading.Worker` chỉ còn nhận và chấm đúng **1 bài (`1012`)**.
  - Khi kiểm tra `GET /api/submissions/{id}`, bài `1012` có `"status":"Graded"`, còn **3 bài `1011`, `1013`, `1014` bị kẹt mãi ở `"status":"Processing"`**.
- **Giải thích & Đề xuất cách sửa (Fanout Exchange — Bài 7):** Một hàng đợi với nhiều consumer mặc định chạy cơ chế **competing consumers (chia việc — mỗi tin chỉ giao cho MỘT bên)**, không phải sao chép cho mọi bên. Để vừa chấm bài vừa gửi thông báo độc lập, cần để `Grading.Worker` sau khi chấm xong phát sự kiện `SubmissionGraded` lên một **`fanout` exchange**, rồi tạo hai hàng đợi riêng (`edusubmit.notification.queue` và `edusubmit.audit.queue`) cùng bind vào exchange đó để mỗi dịch vụ nhận trọn vẹn 100% thông điệp.

![LoiGiai BT4 - Notification Worker tranh việc trên cùng hàng đợi](anh/BT4-notification.png)
