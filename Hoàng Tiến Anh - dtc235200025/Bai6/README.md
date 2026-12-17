# Bài 6 — Hàng đợi RabbitMQ và Worker Service

Sinh viên: **dtc235200025 — Hoàng Tiến Anh**. Môn Phát triển ứng dụng phân tán.
Thực hiện theo `Bai6_Hang-doi-RabbitMQ-Worker_Bai-giang.pdf`, gồm PI 6.2, PI 6.3, luyện tập Priority và BT1–BT4.

## Nội dung và kết quả kiểm tra

- `TaskQueueDemo`: hợp đồng, console gửi việc, Worker Service nhận; ACK/NACK ba trường hợp; ưu tiên 3 xử lý 1 giây; đếm việc và NACK khi dừng.
- `AsyncQueueSubmissionSystem`: hợp đồng, API nhận bài, Grading.Worker chấm 2 giây; Notification.Worker phục vụ BT4.
- `Shared/QueueWorker.cs`: vòng đời kết nối, consumer và xử lý ACK/NACK dùng chung.
- `requests.http`: 10 ca thử, có priority 3/9, thiếu answerText, JSON hỏng và tắt broker.
- `compose.yaml`: RabbitMQ management và volume giữ dữ liệu qua lần tạo lại container.
- Đã build **cả hai solution: 0 lỗi, 0 cảnh báo**, .NET SDK 10.0.403, RabbitMQ.Client 7.2.2.
- Các kiểm tra HTTP không cần broker được ghi tại `verification.txt`; có script chạy lại.
- **Đã chạy thật toàn bộ bộ thử RabbitMQ và BT1–BT4**, RabbitMQ 3.13.7 trên Docker Desktop. Kết quả, log và ảnh trang quản trị tại [evidence/20261217-102236](evidence/20261217-102236/results.json).
- Script chạy lại: `python scripts/Run-Lab.py` (cần queue rỗng, không có consumer khác). Script chỉ kết thúc các tiến trình do chính nó khởi chạy, không purge queue.

## Chạy bài (PowerShell tại thư mục bài 6)

Cần .NET SDK 10 và Docker Desktop đang chạy. Nếu máy chưa có Docker Desktop, cài và khởi động Docker trước.

```powershell
./scripts/Start-RabbitMq.ps1
dotnet build TaskQueueDemo/TaskQueueDemo.slnx
dotnet build AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx
```

Mở `http://localhost:15672`, đăng nhập `guest` / `guest`. AMQP dùng cổng 5672.

### TaskQueueDemo

Đã thử gửi 5 việc khi chưa bật worker: `demo.task.queue` Ready=5, Unacked=0. [Ảnh thật](evidence/20261217-102236/demo-ready5.png). Bật worker xử lý hết; gửi thêm mức 3, lỗi tạm và JSON hỏng đều đúng nhánh ACK/NACK: [log](evidence/20261217-102236/demo-worker.log).

```powershell
dotnet run --project TaskQueueDemo/src/MessageSender -- 5
```

Cửa sổ khác:

```powershell
dotnet run --project TaskQueueDemo/src/TaskProcessor
```

Các ca luyện tập (giữ worker đang chạy):

```powershell
dotnet run --project TaskQueueDemo/src/MessageSender -- 3 gap 3
dotnet run --project TaskQueueDemo/src/MessageSender -- 1 tam-thoi
dotnet run --project TaskQueueDemo/src/MessageSender -- hong
```

Mức 3 in priority=3, làm 1 giây; mức khác làm 2 giây. `tam-thoi` NACK requeue=true lần đầu, lần giao lại xử lý thành công. `hong` bị NACK requeue=false. Ctrl+C in tổng số việc và số lần NACK.
Mã việc dùng GUID để không trùng khi chạy sender nhiều lần.

### EduSubmit

Cửa sổ API:

```powershell
dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api -- --urls http://localhost:5000
```

Mở `requests.http` bằng REST Client, gửi ca nộp hợp lệ. Lấy `submissionId` từ phản hồi rồi cập nhật biến đầu file. Cửa sổ worker:

```powershell
$env:WORKER_NAME='W1'
dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
```

Worker in `Da cham submission ... score=..., student=dtc235200025, priority=...`.
Điểm theo độ dài AnswerText: ≥80 ký tự: 10; ≥40: 8; ≥12: 6; còn lại: 3.
Tên broker đổi bằng `$env:RabbitMQ__HostName='localhost'`; worker còn nhận `--Worker:Name=W2`, `--Worker:PrefetchCount=1`, `--Worker:DelaySeconds=2`.

## Giải thích luồng 5 bước

```mermaid
sequenceDiagram
    participant SV as Sinh viên
    participant API as Submission.Api
    participant Q as RabbitMQ
    participant W as Grading.Worker
    SV->>API: 1. POST bài nộp
    API->>Q: 2. JSON persistent vào queue durable
    Q-->>API: Publisher confirm
    API-->>SV: 3. 202 Processing + Location/statusUrl
    Q->>W: 4. Giao cho một worker rảnh
    W->>W: Chấm 2 giây, in điểm
    W->>Q: 5. ACK sau khi chấm xong
```

202 nghĩa là đã tiếp nhận để xử lý, chưa có điểm để trả 200. Chấm vẫn mất 2 giây; API chỉ không giữ kết nối HTTP chờ chấm. Không cam kết API luôn trả trong 10ms: kết nối đầu và tải thực tế ảnh hưởng thời gian. API chờ broker xác nhận publish, không chờ worker. Worker có thể nhận và hoàn tất rất sớm nên không nên suy diễn thứ tự tuyệt đối giữa nhận 202 và worker nhận việc.

**Ready**: thông điệp đang chờ giao. **Unacked**: đã giao nhưng chưa được xác nhận; prefetch=1 giới hạn mỗi consumer cầm một thông điệp chưa ACK. Chấm xong mới ACK; thông điệp hỏng NACK không requeue; lỗi tạm NACK có requeue. Tắt tiến trình trước ACK làm việc được giao lại, cờ `Redelivered` in `GIAO LAI`.

Queue durable + message persistent giữ việc qua khởi động lại broker với volume còn nguyên. Publisher confirms giúp tránh trả 202 trước khi broker xác nhận; không bảo đảm exactly-once. Mất kết nối đúng lúc publish có thể gây kết quả không chắc chắn; gửi lại có thể tạo việc trùng.

Đúng phạm vi một chiều của giáo trình, worker chỉ in điểm: **GET vẫn Processing kể cả đã chấm**. Store ở bộ nhớ mất khi API khởi động lại. Bài thật cần CSDL và idempotency; vòng phản hồi có thể dùng PUT result hoặc sự kiện SubmissionGraded (Bài 7). Không diễn giải Processing là worker chưa chấm.

## BT1 — Priority

Priority đặt cuối cả hai record, mặc định 1 để máy khách cũ tiếp tục gửi được. API chấp nhận 1–3, giá trị 9 trả 400; worker in Priority. Đây là thông tin nghiệp vụ, **chưa làm RabbitMQ đổi thứ tự giao** vì queue không khai báo x-max-priority. Luyện tập TaskQueueDemo riêng cho priority 3 làm 1 giây; EduSubmit vẫn chấm 2 giây cho mọi mức.

## BT2 — Ba worker, mười bài

Mở ba cửa sổ, mỗi cửa sổ chạy lệnh worker với WORKER_NAME tương ứng W1, W2, W3. Sau khi cả ba báo đang lắng nghe:

```powershell
./scripts/Send-Ten.ps1
```

Kết quả thật: đủ 10 ID khác nhau, không trùng giữa các worker. Từ bắt đầu gửi đến dòng chấm cuối: **8.21 giây**, thời gian chấm cấu hình 2 giây/bài. Phân bố không bắt buộc 3/3/4; worker nhanh có thể làm nhiều hơn. [Ảnh hàng đợi kết thúc](evidence/20261217-102236/bt2-complete.png).

| Worker | SubmissionId đã chấm (log thật) | Số lượng |
|---|---|---|
| [W1](evidence/20261217-102236/bt2-W1.log) | 1004, 1007, 1010, 1013 | 4 |
| [W2](evidence/20261217-102236/bt2-W2.log) | 1005, 1008, 1011 | 3 |
| [W3](evidence/20261217-102236/bt2-W3.log) | 1006, 1009, 1012 | 3 |

## BT3 — Giao lại trước ACK

Chỉ chạy một worker, đặt `$env:GRADING_DELAY_SECONDS='10'`, tên W1. Gửi một bài hợp lệ, đợi log `Nhan`, xem Unacked=1. Dùng Task Manager kết thúc đúng tiến trình Grading.Worker đang thử; không kill nhầm API. Khi kết nối được broker phát hiện đóng, dự kiến Ready=1, Unacked=0. Bật W2 (đặt delay=2), quan sát `GIAO LAI` rồi `Da cham`, cuối cùng Ready=Unacked=0. Chụp ảnh từng trạng thái và log. Sau thử: `Remove-Item Env:GRADING_DELAY_SECONDS -ErrorAction SilentlyContinue`.

```powershell
docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged consumers
```

Đã thử với submission **1014**: [trước kill: Ready=0, Unacked=1](evidence/20261217-102236/bt3-before-kill.png) → [sau kill: Ready=1, Unacked=0](evidence/20261217-102236/bt3-after-kill.png) → [chấm lại xong: 0/0](evidence/20261217-102236/bt3-complete.png). [Log W2 có GIAO LAI](evidence/20261217-102236/bt3-redelivery-W2.log). Lần thử tự động đặt delay W1=120 giây để đủ thời gian chụp ảnh trước kill; W2 chấm 2 giây. ACK thủ công bảo đảm at-least-once; worker có thể xử lý lại nếu hoàn thành nghiệp vụ nhưng sập trước ACK. Muốn chống trùng phải lưu SubmissionId đã xử lý trong CSDL bằng thao tác nguyên tử.

## BT4 — Notification.Worker cùng queue

Giữ một Grading.Worker chạy và mở thêm:

```powershell
dotnet run --project AsyncQueueSubmissionSystem/src/Notification.Worker
```

Gửi nhiều bài. Dự kiến một số được Grading.Worker chấm, số khác bị Notification.Worker nhận, ghi nhật ký rồi ACK: worker chấm không nhận những bài đó. Cả hai **chia nhau**, không cùng nhận mỗi bài. Đo thật: Grading chấm [1015, 1017, 1019]; Notification chỉ ghi log [1016, 1018, 1020]. Hai tập không giao nhau, hợp lại đủ 6 bài. [Log grading](evidence/20261217-102236/bt4-grading.log), [log notification](evidence/20261217-102236/bt4-notification.log). Chỉ chạy Notification.Worker khi thử BT4, sau đó Ctrl+C dừng nó.

Cách sửa: giữ queue chấm riêng. Sau chấm, Grading.Worker phát `SubmissionGraded` tới fanout exchange; notification và audit mỗi bên bind một queue riêng. Exchange sao chép sự kiện đến mọi queue, các worker cùng một loại trong từng queue vẫn chia nhau. Notification không tiêu thụ hàng đợi công việc chấm nữa.

## Phá thử

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| Thiếu answerText | 400, không gửi queue | Đã kiểm tra: 400 | Kiểm tra đầu vào trước publish |
| JSON hỏng `{ abc` | 400 | Đã kiểm tra: 400 | ASP.NET không bind được body |
| Priority=9 | 400 | Đã kiểm tra: 400 | Chỉ nhận 1–3 |
| StudentId rỗng | 400 | Đã kiểm tra: 400 | Bắt buộc định danh SV |
| Broker không chạy, POST hợp lệ | 503 | Xem verification.txt | Bắt lỗi gửi và trả ProblemDetails; bỏ bản ghi Processing vừa tạo |
| Worker tắt, gửi 3 bài | 202; Ready tăng 3 | Đã chạy: 202 ×3, Ready=3, Unacked=0 ([ảnh](evidence/20261217-102236/worker-off-ready3.png)) | Broker nhận thay worker |
| Kill worker trước ACK | Unacked chuyển về Ready | Đã chạy: 0/1 → 1/0, W2 GIAO LAI ([log](evidence/20261217-102236/bt3-redelivery-W2.log)) | Broker giao lại khi mất kết nối |
| Notification cùng queue | Chia nhau, một số bài không chấm | Đã chạy: 3 bài chấm, 3 bài chỉ thông báo | Competing consumers |
| Khai báo cùng queue khác durable | 406 PRECONDITION_FAILED | Đã chạy qua management HTTP: 400, nội dung inequivalent arg durable trong results.json (AMQP tương ứng lỗi 406) | Thuộc tính queue phải thống nhất |

Khác mã tối giản của slide: thiếu AnswerText trả 400 thay vì gây lỗi worker; broker lỗi trả 503 có kiểm soát thay vì 500; timeout gửi 10 giây. Dùng Console logging để chạy được bằng tài khoản thường trên Windows.

## Kiểm tra HTTP độc lập broker

Khi API chạy, RabbitMQ dừng:

```powershell
python scripts/Check-Http.py
```

Script assert mã HTTP của 7 ca, ghi `verification.txt`. Script này không thay thế thử gửi/nhận RabbitMQ.

## Git và nộp bài

Bản nộp theo [README repository lớp](https://github.com/PTUDPTK23/CNTTK23E/blob/main/README.md): chỉ thay đổi `Hoàng Tiến Anh - dtc235200025/Bai6/`, gồm hai solution, `AnhKetQua/`, README và các file chạy thử. Không nộp bin/, obj/ hay công cụ tạm.

Fork: `dtc235200025-tech/CNTTK23E`; nhánh `bai6-dtc235200025`, dựa trên main mới nhất của lớp. Tiêu đề PR: **Bai6 - dtc235200025 - Hoàng Tiến Anh**. Các phần được commit riêng theo cấu hình, hợp đồng, sender, worker, API, HTTP, minh chứng và báo cáo; mọi sửa bổ sung tiếp tục trên cùng nhánh PR.

## Minh chứng thực nghiệm đã lưu

Lần chạy hoàn tất: `2026-12-17T10:22:36.241169`. [Kết quả JSON](evidence/20261217-102236/results.json) lưu phản hồi HTTP, thời gian và snapshot đầy đủ từ RabbitMQ Management API.

- [5 việc chờ trong TaskQueueDemo](evidence/20261217-102236/demo-ready5.png).
- [3 bài được nhận khi worker tắt](evidence/20261217-102236/worker-off-ready3.png), [bật worker xử lý hết](evidence/20261217-102236/backlog-complete.png).
- [Worker trước khi kill](evidence/20261217-102236/bt3-before-kill.png), [việc quay lại Ready](evidence/20261217-102236/bt3-after-kill.png), [xử lý lại xong](evidence/20261217-102236/bt3-complete.png).
- [Log API](evidence/20261217-102236/submission-api.log) và [Priority=3 trong worker](evidence/20261217-102236/backlog-worker.log).

Các ảnh PNG chụp trực tiếp trang RabbitMQ Management bằng Chrome headless, không phải hình dựng lại. File JSON kèm ảnh là số liệu API cùng thời điểm. Muốn chạy lại kèm ảnh: cài `playwright` bằng pip, đặt biến `LAB_SCREENSHOTS=1`, rồi chạy `scripts/Run-Lab.py`; script dùng Chrome tại đường dẫn mặc định. Không cần Playwright để chạy bộ thử không chụp ảnh.

Lưu ý khi kiểm chứng: số đếm của trang quản trị cập nhật theo chu kỳ, nên script chờ log xử lý đủ rồi mới kiểm tra queue đã về 0.

## Ảnh kết quả theo README lớp

Các ảnh dưới đây có MSSV. Ảnh 01–04 và 06–08 chụp toàn trang báo cáo log/phản hồi thực đã lưu (có file HTML đi kèm để xem chữ), không phải ảnh cửa sổ terminal; ảnh 05 chụp trực tiếp giao diện quản trị RabbitMQ. Các ảnh Ready/Unacked trong evidence ở trên cũng chụp trực tiếp giao diện RabbitMQ tại thời điểm thí nghiệm.

### 01. Build hai solution không lỗi

![Build 0 lỗi](AnhKetQua/01-build.png)

### 02. MessageSender và TaskProcessor

![Gửi và nhận thông điệp](AnhKetQua/02-sender-worker.png)

### 03. POST trả 202

![POST Accepted](AnhKetQua/03-post-202.png)

### 04. Grading.Worker in Da cham

![Worker chấm bài](AnhKetQua/04-grading.png)

### 05. RabbitMQ Queues Ready/Unacked

![Trang quản trị hàng đợi](AnhKetQua/05-rabbitmq-queues.png)

### 06. BT1 Priority 3 và 9

![Priority 3 trả 202, 9 trả 400](AnhKetQua/06-priority.png)

### 07. Tám ca HTTP

![Kết quả HTTP](AnhKetQua/07-requests.png)

### 08. Các ca phá thử

![Đầu vào không hợp lệ](AnhKetQua/08-pha-thu.png)
