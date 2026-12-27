# Bài 6 - Xử lý bất đồng bộ với hàng đợi RabbitMQ và dịch vụ xử lý nền

Sinh viên: **Nguyễn Công Vĩnh** - MSSV: **DTC251200016** - Lớp CNTT K23E

| Phần | Thư mục | Project |
|---|---|---|
| 1 | `TaskQueueDemo/` | `Messaging.Contracts`, **MessageSender**, **TaskProcessor** (Worker Service) |
| 2 | `AsyncQueueSubmissionSystem/` | `EduSubmit.Contracts`, **Submission.Api**, **Grading.Worker**, `Notification.Worker` (chỉ dùng cho BT4) |

Tất cả ảnh minh chứng nằm trong `anh/`, chụp ở commit **`c544f4c`** (mã hiện trong từng ảnh).

## Cách chạy

**RabbitMQ** (trang quản trị http://localhost:15672, `guest` / `guest`):

```
docker run --name edusubmit-rabbitmq --rm -d -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

**Phần 1 - TaskQueueDemo** (thư mục `Bai6/TaskQueueDemo`):

```
dotnet build TaskQueueDemo.slnx
dotnet run --project src/MessageSender -- 5                              # gửi 5 việc
dotnet run --project src/TaskProcessor                                   # worker W1
dotnet run --project src/TaskProcessor --no-build -- --Worker:Name=W2    # worker W2
```

**Phần 2 - EduSubmit** (thư mục `Bai6/AsyncQueueSubmissionSystem`):

```
dotnet build AsyncQueueSubmissionSystem.slnx
dotnet run --project src/Submission.Api --no-build        # API, http://localhost:5000
dotnet run --project src/Grading.Worker --no-build        # worker, mặc định tên W1, chấm 2 giây/bài
```

Grading.Worker đọc cấu hình từ biến môi trường (không sửa code):

| Biến | Mặc định | Dùng để |
|---|---|---|
| `RabbitMq__HostName` | `localhost` | Địa chỉ RabbitMQ |
| `WORKER_NAME` | `W1` | Tên worker in trong log, phân biệt worker khi chạy nhiều bản |
| `GRADING_DELAY_SECONDS` | `2` | Thời gian chấm mỗi bài. Đặt `60` để kịp quan sát Unacked 1 (PT3) |

Ví dụ trong PowerShell: `$env:WORKER_NAME="W2"; $env:GRADING_DELAY_SECONDS="2"; dotnet run --project src/Grading.Worker --no-build`

Gửi các ca trong `requests.http` bằng REST Client của VS Code.

---

## Ảnh chạy đúng

**CD1 - API và worker:** gửi Ca 2 → API trả **202 Accepted**, `Location: /api/submissions/1002`, body `status: "Processing"`; worker W1 in `Nhan submission 1002` rồi `Da cham submission 1002: score=8, student=SV001, priority=1`.

![CD1](anh/CD1.png)

**CD2 - trang quản trị RabbitMQ, tab Queues:** hàng đợi `edusubmit.grading.jobs` (Features **D** = durable), cột **Ready** và **Unacked**, đều 0 vì worker đã chấm xong và ack.

![CD2](anh/CD2.png)

---

## Ba câu giải thích

### Câu 1. Vì sao POST nộp bài trả 202 Accepted mà không phải 200?

- **202 Accepted** nghĩa là máy chủ **đã nhận** yêu cầu nhưng **chưa xử lý xong**. Đúng với EduSubmit: Submission.Api chỉ ghi trạng thái `Processing`, đẩy việc chấm vào hàng đợi rồi trả lời ngay; việc chấm do Grading.Worker làm sau.
- Nếu trả **200 + điểm** thì API phải chờ chấm xong mới trả lời: thời gian chấm nằm trong phản hồi HTTP, và dịch vụ chấm tắt là nộp bài thất bại.
- Phản hồi 202 kèm `submissionId`, header `Location` và `statusUrl` để máy khách **hỏi lại trạng thái sau** bằng `GET /api/submissions/{id}`.
- Kết quả thật: khi worker tắt, API vẫn trả 202 cho cả 3 bài (PT4a), không hề báo lỗi.

### Câu 2. Luồng 5 bước của một bài nộp

```
 (1) Máy khách ── POST /api/submissions ────────────────────► Submission.Api :5000         [đồng bộ, HTTP]
 (2) Submission.Api: kiểm tra đầu vào (BT1), tạo id, ghi "Processing" vào kho,
     gửi GradingJobMessage vào hàng đợi edusubmit.grading.jobs ──► RabbitMQ :5672      [durable + Persistent]
 (3) Submission.Api ── 202 Accepted + Location + statusUrl ───► Máy khách               [trả ngay, không chờ chấm]
 (4) RabbitMQ giữ việc (Ready) ─ giao cho ─► Grading.Worker (việc chuyển sang Unacked) [bất đồng bộ, prefetch = 1]
 (5) Grading.Worker chấm ─► in "Da cham ..." ─► BasicAck ─► RabbitMQ xóa việc (Ready 0, Unacked 0)
```

- Bước (1) và (3) là **đồng bộ**: máy khách chờ phản hồi HTTP, chỉ vài chục mili giây.
- Từ bước (4) là **bất đồng bộ**: API và worker không cần chạy cùng lúc (tách rời thời gian, xem PT4).
- Worker **chấm xong mới ack** (bước 5). Worker chết trước khi ack thì việc quay lại hàng đợi (xem PT3).
- Hạn chế: `GET /api/submissions/{id}` vẫn trả `Processing` sau khi worker chấm xong, vì kho trạng thái nằm trong RAM của Submission.Api, worker là tiến trình khác không ghi vào được. Muốn có `Graded` cần database dùng chung hoặc worker báo kết quả lại (Bài 7).

### Câu 3. Ready và Unacked trên RabbitMQ là gì?

| Cột | Nghĩa | Thấy trong ảnh |
|---|---|---|
| **Ready** | Thông điệp đang nằm chờ trong hàng đợi, **chưa giao** cho consumer nào | PT4a: worker tắt, nộp 3 bài → **Ready 3** |
| **Unacked** | Đã giao cho consumer nhưng consumer **chưa ack** (đang xử lý) | PT3a: W1 đang chấm 60 giây → **Unacked 1** |
| Chuyển Unacked → Ready | Consumer mất kết nối khi chưa ack, RabbitMQ trả việc về hàng đợi và đánh dấu `Redelivered` | PT3b: tắt W1 → Unacked 0, Ready 3; W2 in `(GIAO LAI)` |
| Về 0 | Consumer ack xong thì RabbitMQ xóa thông điệp | PT4b, CD2: **Ready 0, Unacked 0** |

Đây là cơ chế **at-least-once**: không mất bài khi worker sập, nhưng một bài có thể được giao hai lần, nên worker thật cần **lũy đẳng** (kiểm tra bài đã chấm thì bỏ qua).

---

## Bảng phá thử

| Ca | Thao tác | Dự đoán (trước khi chạy) | Kết quả thật | Giải thích | Ảnh |
|---|---|---|---|---|---|
| **PT1** | Gửi Ca 5: POST thiếu `answerText` | Theo slide (chưa kiểm tra đầu vào): API vẫn 202, worker lỗi, Unacked 1. Code của em đã làm BT1 nên dự đoán bị chặn 400 | **400 Bad Request** `{"error":"studentId va answerText la bat buoc."}`; ô worker không có dòng mới | BT1 thêm kiểm tra ở cửa vào (`string.IsNullOrWhiteSpace`) **trước** khi tạo id và gửi vào hàng đợi, nên bài rỗng không vào hàng đợi, worker không phải xử lý. Trước BT1 (commit `9092a2e`) ca này trả 202 và worker vẫn chấm bài rỗng | ![PT1](anh/PT1.png) |
| **PT2** | `docker stop edusubmit-rabbitmq` (`docker ps` không còn container) rồi gửi Ca 7 | API báo lỗi vì không gửi được vào hàng đợi | **500 Internal Server Error**, `RabbitMQ.Client.Exceptions.BrokerUnreachableException: None of the specified endpoints were reachable` (bên trong: `Connection failed, host 127.0.0.1:5672`, `actively refused`) | API phụ thuộc vào broker ở bước (2): RabbitMQ tắt thì không mở được kết nối nên cả lần nộp thất bại. Hàng đợi tách rời API với **worker**, nhưng không tách rời API với **broker** | ![PT2](anh/PT2.png) |
| **PT3** | Chạy W1 với `GRADING_DELAY_SECONDS=60`, gửi Ca 2; trong lúc W1 đang chấm thì Ctrl+C tắt W1; bật worker khác `WORKER_NAME=W2` | Bài đang chấm dở không mất mà quay lại hàng đợi, W2 nhận lại có chữ GIAO LAI | **PT3a:** W1 `Nhan submission 1009 ... dang cham 60s`, `rabbitmqctl list_queues` → `edusubmit.grading.jobs 0 1` (**Unacked 1**). **PT3b:** sau khi Ctrl+C tắt W1 lúc đang chấm dở bài 1010 → `list_queues` → `3 0` (**Ready 3, Unacked 0**: bài 1010 bị trả về cộng 1011, 1012 đang chờ); bật W2 → `[W2] Nhan submission 1010 (priority=1) (GIAO LAI)` rồi chấm 1010, 1011, 1012 | W1 chưa ack nên khi kết nối đứt RabbitMQ đưa thông điệp từ Unacked về Ready và gắn `Redelivered = true`; W2 nhận lại. Nhờ ack thủ công đặt **sau** khi chấm xong | ![PT3a](anh/PT3a.png) ![PT3b](anh/PT3b.png) |
| **PT4** | Tắt worker (Enter), gửi Ca 2 ba lần, xem hàng đợi; sau đó bật lại worker | API vẫn trả 202, bài nằm chờ Ready 3; bật worker thì chấm hết, Ready về 0 | **PT4a:** cả 3 lần **202** (id 1013, 1014, 1015), `list_queues` → `3 0` (**Ready 3**). **PT4b:** bật W2 → chấm 1013, 1014, 1015 (mỗi bài 2 giây, `score=8`), `list_queues` → `0 0` | **Tách rời thời gian**: API không cần worker đang chạy; RabbitMQ giữ việc (hàng đợi durable, thông điệp Persistent) cho tới khi có worker. Không bài nào mất | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |

---

## Phần 1: TaskQueueDemo

| Bước | Làm gì | Kết quả quan sát được |
|---|---|---|
| B2–B3 | Tạo solution 3 project, hợp đồng `TaskMessage(TaskId, TaskName, Priority, CreatedAt)` | Build 0 lỗi |
| B4 | MessageSender gửi 5 việc, chưa bật worker | Tab Queues: `demo.task.queue` **Ready 5, Unacked 0**, Features **D** |
| B5 | TaskProcessor là Worker Service, `IConnection` singleton, `AutomaticRecoveryEnabled = true` | Worker kết nối, hiện ở tab Connections |
| B6 | Consumer nhận nhưng **chưa ack** | Đang chạy: **Ready 0, Unacked 5**; Ctrl+C → **Ready 5**; chạy lại nhận lại đúng TASK-0001..0005 |
| B7 | Ack/nack + `BasicQos(prefetch = 1)`, 2 worker W1, W2 | W1 nhận 1, 3, 5; W2 nhận 2, 4, mỗi việc đúng một worker. Việc `tam-thoi`: W1 nack `requeue: true` → W2 nhận `(GIAO LAI)`. Thông điệp không phải JSON: nack `requeue: false` → bị bỏ |
| B8 | Cấu hình ngoài code | Thứ tự ưu tiên: đối số `--Worker:Name=W2` > biến môi trường `Worker__DelaySeconds` > `appsettings.json` |

---

## Bài tập

### BT1 (bắt buộc): Priority và kiểm tra đầu vào

- `Messages.cs`: thêm `int Priority = 1` vào **cuối** `SubmitAssignmentRequest` và `GradingJobMessage` (có mặc định để máy khách cũ và thông điệp cũ vẫn đọc được).
- `Submission.Api`: thiếu `studentId`/`answerText` → **400**; `Priority is < 1 or > 3` → **400** `priority chi nhan 1 (thuong), 2 (cao), 3 (khan).`; truyền Priority vào `GradingJobMessage`.
- `Grading.Worker`: in `priority=...` trong log.
- Kết quả: Ca 8 (priority 3) → 202, worker in `(priority=3)`; Ca 9 (priority 9) → 400; Ca 5 (thiếu answerText) → 400 (xem PT1).

![p3](anh/bt1-priority3-202.png)
![p9](anh/bt1-priority9-400.png)

Priority ở đây chỉ để in ra; muốn hàng đợi ưu tiên thật cần `x-max-priority` khi khai báo hàng đợi.

### BT2: ba Grading.Worker cùng lúc, gửi 10 bài

| Worker | Bài đã chấm | Số bài |
|---|---|---|
| W1 | 1009, 1012, 1015, 1018 | 4 |
| W2 | 1011, 1014, 1017 | 3 |
| W3 | 1010, 1013, 1016 | 3 |

10 bài xong trong khoảng **8 giây** (1 worker cần khoảng 20 giây). Ba worker nghe chung một hàng đợi là **competing consumers**: mỗi thông điệp chỉ giao cho **một** worker nên không bài nào chấm hai lần; RabbitMQ chia **xoay vòng** (id ở mỗi worker cách nhau 3); prefetch = 1 nên worker xong trước nhận tiếp. Muốn chấm nhanh hơn chỉ cần thêm worker, không sửa API.

![w1](anh/bt2-w1.png)
![w2](anh/bt2-w2.png)

### BT3: tắt worker trước khi ack, bật lại, quan sát giao lại

Xem **PT3** ở bảng phá thử (ảnh PT3a: Unacked 1; PT3b: Ready, `GIAO LAI`).

### BT4: Notification.Worker nghe CÙNG hàng đợi

Project `src/Notification.Worker` cố tình nghe đúng hàng đợi `edusubmit.grading.jobs`, nhận được thông điệp nào thì in `[Notification] Ghi nhat ky ...` rồi ack ngay.

**Cả hai có cùng nhận mọi bài không? Không.** Một hàng đợi nhiều consumer thì các consumer **chia nhau** thông điệp (giống BT2). Notification.Worker ack ngay nên gần như luôn rảnh, Grading.Worker bận 2 giây mỗi bài, vì vậy Notification.Worker lấy mất phần lớn số bài; những bài đó **không được chấm** và đã bị xóa khỏi hàng đợi.

**Đề xuất: fanout exchange (Bài 7)**

```
                         ┌──► hàng đợi grading.jobs ──────► Grading.Worker (1..n worker chia việc)
Submission.Api ─► fanout ┤
   (exchange)            └──► hàng đợi notification.jobs ─► Notification.Worker
```

Gửi vào **fanout exchange** thay vì gửi thẳng vào hàng đợi; mỗi dịch vụ có **hàng đợi riêng** bind vào exchange; fanout **sao chép** mỗi thông điệp tới mọi hàng đợi; trong từng hàng đợi các worker cùng loại vẫn chia việc. Thêm dịch vụ mới chỉ cần tạo hàng đợi mới và bind, không sửa API.

| | Một hàng đợi, nhiều consumer | Fanout, mỗi bên một hàng đợi |
|---|---|---|
| Mỗi thông điệp đến | **Một** consumer (chia việc) | **Mọi** hàng đợi (sao chép) |
| Dùng khi | Nhiều worker cùng làm **một** loại việc | Nhiều dịch vụ làm việc **khác nhau** trên cùng sự kiện |

---

## requests.http (9 ca, mỗi ca có dòng `# Mong đợi:`)

| Ca | Nội dung | Mong đợi |
|---|---|---|
| 1 | `GET /` | 200 `Submission.Api dang chay...` |
| 2 | Nộp bài hợp lệ (CD1, PT3, PT4) | 202 + `submissionId`, `Location`, `statusUrl` |
| 3 | `GET /api/submissions/1001` | 200 `Processing` |
| 4 | `GET /api/submissions/9999` | 404 |
| 5 | Thiếu `answerText` (PT1) | 400 |
| 6 | JSON hỏng `{ abc` | 400 |
| 7 | Tắt RabbitMQ rồi gửi (PT2) | 500 `BrokerUnreachableException` |
| 8 | BT1: priority 3 | 202 |
| 9 | BT1: priority 9 | 400 |

## Sự cố gặp khi làm (ghi thêm, không thuộc 4 ca phá thử)

| Sự cố | Hiện tượng | Nguyên nhân, cách sửa |
|---|---|---|
| Gọi :5000 khi API nghe :5098 | REST Client: "The connection was rejected" | `launchSettings.json` còn cổng ngẫu nhiên; sửa `applicationUrl` thành `http://localhost:5000` |
| `Program.cs` vẫn là mẫu `dotnet new web` | `GET /` → `Hello World!`, POST → 404 | Chưa có endpoint; khác "connection rejected" vì đã có phản hồi HTTP |
| Build khi worker đang chạy | `MSB3027 ... file is locked by Grading.Worker` | Tiến trình đang chạy giữ file trong `bin`; tắt hết rồi build, hoặc chạy thêm worker bằng `--no-build` |
| Gõ lệnh vào ô terminal worker đang chạy | Worker thoát, lệnh không chạy | Dòng gõ vào bị `Console.ReadLine()` của worker nhận làm "Enter để thoát" |
