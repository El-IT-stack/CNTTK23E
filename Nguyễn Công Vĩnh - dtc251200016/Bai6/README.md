# Bài 6 - Xử lý bất đồng bộ với hàng đợi RabbitMQ và dịch vụ xử lý nền

Sinh viên: **Nguyễn Công Vĩnh** - MSSV: **DTC251200016** - Lớp CNTT K23E

Bài gồm hai phần:

| Phần | Thư mục | Nội dung |
|---|---|---|
| 1 | `TaskQueueDemo/` | Ví dụ nhỏ: MessageSender gửi việc vào hàng đợi, TaskProcessor (Worker Service) nhận, xử lý, ack/nack |
| 2 | `AsyncQueueSubmissionSystem/` | EduSubmit: Submission.Api nhận bài trả **202**, Grading.Worker chấm bài ở nền qua RabbitMQ; BT1–BT4 |

## Cách chạy

**Cửa sổ 1 - RabbitMQ** (trang quản trị: http://localhost:15672, tài khoản `guest` / `guest`):

```
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

**Phần 1 - TaskQueueDemo** (thư mục `Bai6/TaskQueueDemo`):

```
dotnet build TaskQueueDemo.slnx
dotnet run --project src/MessageSender -- 5                  # gửi 5 việc
dotnet run --project src/TaskProcessor                       # worker W1
dotnet run --project src/TaskProcessor --no-build -- --Worker:Name=W2   # worker W2 (dùng chung thư mục bin nên --no-build)
```

**Phần 2 - EduSubmit** (thư mục `Bai6/AsyncQueueSubmissionSystem`):

```
dotnet build AsyncQueueSubmissionSystem.slnx
dotnet run --project src/Submission.Api       # cửa sổ 2, nghe http://localhost:5000
dotnet run --project src/Grading.Worker       # cửa sổ 3 (mở thêm worker: thêm --no-build)
```

Sau đó gửi các ca trong `requests.http` bằng REST Client của VS Code.

> Trước khi build lại, phải tắt các tiến trình đang chạy, nếu không sẽ gặp lỗi khóa file MSB3027 (xem bảng phá thử):
> `Stop-Process -Name Grading.Worker, Submission.Api -ErrorAction SilentlyContinue`

---

## Phần 1: TaskQueueDemo

Cấu trúc: `Messaging.Contracts` (hợp đồng `TaskMessage`, tên hàng đợi `demo.task.queue`), `MessageSender` (producer, console), `TaskProcessor` (consumer, Worker Service với `BackgroundService`).

| Bước | Làm gì | Kết quả quan sát được |
|---|---|---|
| B2–B3 | Tạo solution 3 project, hợp đồng `TaskMessage(TaskId, TaskName, Priority, CreatedAt)` | Build 0 lỗi |
| B4 | MessageSender gửi 5 việc, chưa bật worker | Tab Queues: `demo.task.queue` **Ready 5, Unacked 0**, Consumers 0, Features **D** (durable) |
| B5 | TaskProcessor là Worker Service, `IConnection` đăng ký singleton, `AutomaticRecoveryEnabled = true` | Worker kết nối, hiện trong tab Connections |
| B6 | Consumer nhận nhưng **chưa ack** | Trong lúc chạy: **Ready 0, Unacked 5**. Ctrl+C tắt worker: quay về **Ready 5**. Chạy lại: nhận lại đúng TASK-0001..0005 |
| B7 | Thêm ack/nack + `BasicQos(prefetch = 1)`, chạy 2 worker W1, W2 | W1 nhận việc 1, 3, 5; W2 nhận 2, 4: **mỗi việc đúng một worker**, không trùng. Việc tên `tam-thoi`: W1 nack `requeue: true` → W2 nhận `(GIAO LAI)` rồi ack. Thông điệp hỏng: nack `requeue: false` → bị bỏ. Tổng W1 3, W2 3; hàng đợi về Ready 0, Unacked 0 |
| B8 | Cấu hình ngoài code | Thứ tự ưu tiên: đối số dòng lệnh `--Worker:Name=W2` > biến môi trường `Worker__DelaySeconds=5` (dấu `__` thay cho `:`) > `appsettings.json` |

---

## Phần 2: EduSubmit với hàng đợi (AsyncQueueSubmissionSystem)

| Project | Vai trò |
|---|---|
| `EduSubmit.Contracts` | Hợp đồng chung: `MessagingNames.GradingQueue = "edusubmit.grading.jobs"`, `SubmitAssignmentRequest`, `GradingJobMessage`, `SubmissionAcceptedResponse`, `SubmissionStatusResponse` |
| `Submission.Api` | **Producer**, web, cổng 5000. Nhận bài, ghi trạng thái `Processing`, đẩy việc vào hàng đợi, trả **202** |
| `Grading.Worker` | **Consumer**, console, không mở cổng nào. Lấy việc, chấm theo độ dài câu trả lời (≥80 ký tự: 10, ≥40: 8, ≥12: 6, còn lại 3), chờ 2 giây, **chấm xong mới ack** |
| `Notification.Worker` | Chỉ dùng cho **BT4** (cố tình nghe chung hàng đợi để quan sát) |

### Vì sao API trả 202 Accepted mà không phải 200

- **202 Accepted** nghĩa là: máy chủ **đã nhận** yêu cầu nhưng **chưa xử lý xong**. Đúng với EduSubmit: API chỉ nhận bài và xếp việc vào hàng đợi, còn việc chấm do Grading.Worker làm sau.
- Nếu trả **200 + điểm** thì API phải chờ chấm xong mới trả lời (như Bài 5 gọi gRPC): thời gian chấm nằm trong phản hồi HTTP, dịch vụ chấm tắt là nộp bài thất bại.
- Phản hồi 202 kèm `submissionId`, header `Location` và `statusUrl` để máy khách **hỏi lại trạng thái sau** (`GET /api/submissions/{id}`).
- Kết quả thật: API trả 202 chỉ sau vài chục đến vài trăm mili giây, kể cả khi **không có worker nào chạy** (xem thí nghiệm 1).

![202](anh/e3-ca2-202.png)

### Luồng 5 bước

```
 (1) Máy khách ── POST /api/submissions ──────────────────► Submission.Api :5000          [đồng bộ, HTTP]
 (2) Submission.Api: tạo id (1001...), ghi "Processing" vào kho,
     gửi GradingJobMessage vào hàng đợi edusubmit.grading.jobs ──► RabbitMQ :5672       [durable + Persistent]
 (3) Submission.Api ── 202 Accepted + Location + statusUrl ──► Máy khách                 [trả ngay, không chờ chấm]
 (4) RabbitMQ giữ việc (Ready) ─ giao cho ─► Grading.Worker (việc chuyển sang Unacked)  [bất đồng bộ, prefetch = 1]
 (5) Grading.Worker chấm 2 giây ─► in "Da cham ..." ─► BasicAck ─► RabbitMQ xóa việc (Ready 0, Unacked 0)

 (+) Máy khách GET statusUrl ─► Submission.Api đọc kho trong RAM của chính nó
```

Bước (1) và (3) là đồng bộ (máy khách chờ phản hồi HTTP). Từ bước (4) là bất đồng bộ: API và worker **không cần chạy cùng lúc** (tách rời thời gian).

### Ready và Unacked

| Cột | Nghĩa | Đã thấy khi nào |
|---|---|---|
| **Ready** | Thông điệp đang nằm chờ trong hàng đợi, **chưa giao** cho consumer nào | 4 bài nộp khi chưa có worker: **Ready 4**. Tắt worker rồi nộp 3 bài: **Ready 3** |
| **Unacked** | Đã giao cho consumer nhưng consumer **chưa ack** | Worker đang chấm: Unacked = 1 (vì prefetch = 1). Worker bị giết khi chưa ack: Unacked trở lại **Ready** |
| **Total** | Ready + Unacked | |

![Ready 4](anh/e3-queue-ready4.png)

Khi bật Grading.Worker, 4 bài tồn đọng (nộp lúc 10:46) được chấm lần lượt lúc 10:54, mỗi bài 2 giây:

![worker cham](anh/e5-worker-cham.png)

Bài 1005 ở ảnh trên là ca **thiếu answerText** gửi khi chưa làm BT1: API vẫn nhận (202) và worker chấm 3 điểm cho bài rỗng (xem bảng phá thử).

**Hạn chế quan sát được:** worker đã in "Da cham submission 1001" nhưng `GET /api/submissions/1001` vẫn trả `"status": "Processing"`. Lý do: kho trạng thái là `ConcurrentDictionary` nằm trong RAM của tiến trình Submission.Api; Grading.Worker là tiến trình khác, không có code ghi kết quả về và cũng không với tới RAM đó. Muốn trạng thái đổi thành `Graded` thì cần **database dùng chung** cho API và worker, hoặc worker báo kết quả lại (gọi API, hay phát sự kiện ở Bài 7).

![processing](anh/e5-ca3-processing.png)

### Thí nghiệm 1: tắt worker, nộp bài, bật lại

| Bước | Kết quả thật |
|---|---|
| Tắt Grading.Worker, gửi ca 2 ba lần | Cả 3 lần **202 Accepted** (id 1006, 1007, 1008), API không hề báo lỗi |
| Xem tab Queues | `edusubmit.grading.jobs` **Ready 3, Unacked 0** |
| Bật lại worker | 3 bài được chấm tiếp, không bài nào mất |

![1008](anh/tn1-ca2-202-1008.png)
![ready 3](anh/tn1-worker-tat-ready3.png)

---

## BT1 (bắt buộc): Priority và kiểm tra đầu vào

**Đã sửa:**

- `Messages.cs`: thêm `int Priority = 1` vào **cuối** `SubmitAssignmentRequest` và `GradingJobMessage`. Đặt ở cuối và có giá trị mặc định để máy khách cũ (không gửi priority) và các thông điệp cũ còn trong hàng đợi vẫn đọc được.
- `Submission.Api/Program.cs`: kiểm tra ở **cửa vào**, trước khi tạo id và trước khi gửi vào hàng đợi:
  - thiếu `studentId` hoặc `answerText` (`string.IsNullOrWhiteSpace`) → **400** `{"error":"studentId va answerText la bat buoc."}`
  - `Priority is < 1 or > 3` → **400** `{"error":"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."}`
  - truyền `request.Priority` vào `GradingJobMessage`.
- `Grading.Worker/Program.cs`: in `priority=...` trong log "Nhan" và "Da cham".
- `requests.http`: thêm ca 8 (priority 3) và ca 9 (priority 9).

**Kết quả thật:**

| Ca | Kết quả |
|---|---|
| Ca 8: priority 3 | **202**, submissionId 1001, worker in `(priority=3)` |
| Ca 9: priority 9 | **400** `priority chi nhan 1 (thuong), 2 (cao), 3 (khan).` |
| Ca 5: thiếu answerText | **400** `studentId va answerText la bat buoc.` (trước BT1 là 202) |

Hai ca bị 400 không tạo id nào vì bị chặn trước `CreateProcessingSubmission()`.

![p3](anh/bt1-priority3-202.png)
![p9](anh/bt1-priority9-400.png)
![thieu](anh/bt1-thieu-answer-400.png)

Lưu ý: Priority ở đây **chỉ để in ra**, chưa làm bài khẩn được chấm trước. Muốn hàng đợi ưu tiên thật cần khai báo thêm `x-max-priority` khi tạo hàng đợi.

---

## BT2: ba Grading.Worker cùng lúc, gửi 10 bài

Chạy 3 worker (w1, w2, w3; worker 2 và 3 dùng `--no-build`), gửi ca 2 mười lần liên tiếp (id 1009–1018).

| Worker | Bài đã chấm | Số bài |
|---|---|---|
| W1 | 1009, 1012, 1015, 1018 | 4 |
| W2 | 1011, 1014, 1017 | 3 |
| W3 | 1010, 1013, 1016 | 3 |

Thời gian: bài đầu nhận lúc 11:10:33, bài cuối chấm xong lúc 11:10:41, tức **khoảng 8 giây** cho 10 bài. Một worker sẽ mất khoảng 20 giây (10 × 2 giây).

**Giải thích:**

- Ba worker cùng nghe **một** hàng đợi nên là **competing consumers** (các consumer cạnh tranh): mỗi thông điệp chỉ được giao cho **một** worker. Vì vậy **không bài nào bị chấm hai lần**.
- RabbitMQ chia **xoay vòng** (round-robin): id ở mỗi worker cách nhau đúng 3 (1009 → 1012 → 1015 → 1018), vì có 3 consumer.
- Có `prefetch = 1` nên mỗi worker chỉ cầm 1 bài chưa ack; worker nào xong trước thì nhận bài tiếp theo.
- Muốn chấm nhanh hơn chỉ cần **bật thêm worker**, không phải sửa API (mở rộng độc lập).

![w1](anh/bt2-w1.png)
![w2](anh/bt2-w2.png)

---

## BT3: giết worker trước khi ack, bật lại, quan sát giao lại

| Bước | Kết quả thật |
|---|---|
| Có 3 bài chờ (1006–1008). Bật worker, vừa thấy `Nhan submission 1006 -> dang cham...` thì Ctrl+C | Có dòng "Nhan" nhưng **không có** dòng "Da cham" cho 1006 |
| Xem tab Queues | Vẫn **Ready 3, Unacked 0**: bài 1006 chưa được ack nên RabbitMQ trả nó về hàng đợi |
| Bật lại worker | `Nhan submission 1006 (GIAO LAI)` (cờ `Redelivered = true`), sau đó chấm 1007, 1008 |
| Xem tab Queues | **Ready 0, Unacked 0** |

![giet](anh/bt3-giet-worker.png)
![ready3](anh/bt3-sau-khi-giet-ready3.png)
![giao lai](anh/bt3-giao-lai.png)
![ready0](anh/bt3-cham-xong-ready0.png)

**Nhận xét:** đây là cơ chế **at-least-once** (mỗi việc được giao ít nhất một lần, có thể nhiều hơn). Vì worker **chấm xong mới ack**, worker sập giữa chừng không làm mất bài. Ngược lại một bài có thể được xử lý **hai lần**: nếu worker đã ghi điểm vào database rồi mới sập trước khi ack, lần giao lại sẽ ghi điểm lần nữa. Vì vậy worker trong hệ thống thật cần **lũy đẳng** (idempotent consumer), ví dụ kiểm tra `SubmissionId` đã chấm thì bỏ qua.

---

## BT4: Notification.Worker nghe CÙNG hàng đợi

Project `src/Notification.Worker` cố tình khai báo và nghe **đúng** hàng đợi `edusubmit.grading.jobs` của Grading.Worker. Mỗi thông điệp nhận được nó chỉ in `[Notification] Ghi nhat ky: submission ... cua ...` rồi ack ngay.

**Câu hỏi: cả hai có cùng nhận mọi bài không?**

**Không.** Một hàng đợi có nhiều consumer thì các consumer **chia nhau** thông điệp (giống hệt BT2), không phải mỗi bên nhận một bản. Notification.Worker ack ngay nên gần như luôn rảnh, trong khi Grading.Worker bận 2 giây cho mỗi bài, vì vậy Notification.Worker lấy mất phần lớn số bài. Những bài nó lấy **không bao giờ được chấm** và đã bị xóa khỏi hàng đợi.

**Kết quả chạy thật** (chạy API + Grading.Worker + Notification.Worker, gửi ca 2 bốn lần):

```
(dán log của Grading.Worker và Notification.Worker vào đây)
```

**Đề xuất sửa: dùng fanout exchange (Bài 7)**

```
                         ┌──► hàng đợi grading.jobs ──────► Grading.Worker (1..n worker chia việc)
Submission.Api ─► fanout ┤
   (exchange)            └──► hàng đợi notification.jobs ─► Notification.Worker
```

- Submission.Api gửi thông điệp vào một **fanout exchange** thay vì gửi thẳng vào hàng đợi (exchange mặc định `""`).
- Mỗi dịch vụ có **hàng đợi riêng** gắn (bind) vào exchange đó. Fanout **sao chép** mỗi thông điệp tới **mọi** hàng đợi, nên cả chấm bài lẫn thông báo đều nhận đủ.
- Trong từng hàng đợi, các worker **cùng loại** vẫn chia việc như BT2.
- Thêm một dịch vụ quan tâm mới (ghi log, gửi email) chỉ cần tạo hàng đợi mới và bind vào exchange, không phải sửa API.

| | Một hàng đợi, nhiều consumer | Fanout, mỗi bên một hàng đợi |
|---|---|---|
| Mỗi thông điệp đến | **Một** consumer (chia việc) | **Mọi** hàng đợi (sao chép) |
| Dùng khi | Nhiều worker cùng làm **một** loại việc | Nhiều dịch vụ làm việc **khác nhau** trên cùng sự kiện |

---

## Phá thử

| Thao tác | Dự đoán (trước khi chạy) | Kết quả thật | Giải thích |
|---|---|---|---|
| **POST thiếu `answerText`** (trước BT1, bài 1005) | API chưa kiểm tra đầu vào nên có thể vẫn nhận bài | **202**, worker in `Da cham submission 1005: score=3, student=SV002` | API không kiểm tra đầu vào; worker coi `answerText` null là độ dài 0 nên được 3 điểm. Bài rỗng vẫn có điểm là lỗi. Sau BT1 ca này trả **400** |
| POST JSON hỏng `{ abc` | 400, không vào hàng đợi | **400** `BadHttpRequestException: Failed to read parameter "SubmitAssignmentRequest request"...`; hàng đợi không tăng; body lộ cả stack trace | Minimal API đọc body thất bại **trước khi** vào hàm `MapPost` nên không tạo id, không gửi gì. Stack trace hiện ra vì đang chạy môi trường Development |
| TaskQueueDemo: worker nhận nhưng không ack | Việc bị giữ, tắt worker thì việc quay lại | Đang chạy: **Ready 0, Unacked 5**. Ctrl+C: **Ready 5**. Chạy lại nhận lại đúng 5 việc | Broker chờ ack; kết nối đứt thì mọi việc chưa ack trở về Ready |
| TaskQueueDemo: gửi thông điệp không phải JSON | Worker từ chối và không giao lại | `Thong diep hong, tu choi (nack, requeue=false)`, không lặp lại | `requeue: false` bỏ hẳn thông điệp. Nếu `requeue: true` thì thông điệp hỏng sẽ quay vòng mãi |
| Gửi tới :5000 khi API đang nghe :5098 (chưa sửa `launchSettings.json`) | (sự cố gặp phải khi làm) | REST Client báo **"The connection was rejected"**, không có phản hồi HTTP nào | Không có tiến trình nào nghe ở cổng 5000, lỗi ngay ở bước kết nối. Sửa `applicationUrl` thành `http://localhost:5000` |
| Gọi API khi `Program.cs` vẫn là mẫu `dotnet new web` | (sự cố gặp phải khi làm) | `GET /` trả `Hello World!`, `POST /api/submissions` trả **404**, `Content-Length: 0` | Kết nối được (có dòng `HTTP/1.1 404`) nhưng chưa có endpoint. Khác hẳn "connection rejected" ở trên |
| Build khi API/worker đang chạy | (sự cố gặp phải khi làm) | `error MSB3027 ... The file is locked by: "Grading.Worker (3884), Grading.Worker (15708), Grading.Worker (4868)"` | Tiến trình đang chạy giữ file trong `bin`. Tắt hết (`Stop-Process`) rồi build, hoặc chạy thêm worker bằng `--no-build` |

![json hong](anh/e3-ca6-400.png)

---

## requests.http

| Ca | Nội dung | Kết quả |
|---|---|---|
| 1 | `GET /` | 200 `Submission.Api dang chay...` |
| 2 | Nộp bài hợp lệ | 202 + `submissionId`, `Location`, `statusUrl` |
| 3 | `GET /api/submissions/1001` | 200 `Processing` |
| 4 | `GET /api/submissions/9999` | 404 |
| 5 | Thiếu `answerText` | 400 (trước BT1 là 202) |
| 6 | JSON hỏng `{ abc` | 400 |
| 7 | Ghi chú: tắt RabbitMQ rồi gửi lại ca 2 | 500 `BrokerUnreachableException` |
| 8 | BT1: priority 3 | 202 |
| 9 | BT1: priority 9 | 400 |

## Lịch sử commit

```
Bai6 - B2: tao solution
Bai6 - B3: hop dong TaskMessage
Bai6 - B4: MessageSender gui viec
Bai6 - B5: Worker Service ket noi RabbitMQ
Bai6 - B6: consumer nhan viec (chua ack)
Bai6 - B5: sua ten file appsettings.json
Bai6 - B7: worker ack nack prefetch
Bai6 - E1: tao solution EduSubmit
Bai6 - E2: hop dong EduSubmit
Bai6 - E3: API tra 202 va gui viec
Bai6 - E4: worker cham bai va ack
Bai6 - BT1: priority va kiem tra dau vao
Bai6 - BT4 + README
```
