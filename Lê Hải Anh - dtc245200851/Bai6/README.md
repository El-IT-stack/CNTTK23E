# Bài 6 — RabbitMQ và Worker Service

**Lê Hải Anh — dtc245200851 — CNTT K23E**

Bản nộp lại theo thông báo ngày 17/12/2026. Hai solution gồm các project chạy MessageSender, TaskProcessor, Submission.Api, Grading.Worker và thư viện hợp đồng tương ứng. Có thêm Notification.Worker cho bài luyện tập trong PDF. Hai solution build thành công, 0 warning và 0 lỗi.

## 1. Chạy chương trình

RabbitMQ dùng container edusubmit-rabbitmq, cổng AMQP 5672. Trang quản trị http://localhost:15672 đăng nhập guest / guest.

```powershell
docker start edusubmit-rabbitmq
```

Máy chưa có container có thể tạo một lần bằng lệnh sau.

```powershell
docker run -d --name edusubmit-rabbitmq -p 127.0.0.1:5672:5672 -p 127.0.0.1:15672:15672 rabbitmq:3-management
```

Chuyển vào thư mục Bai6 của bài nộp. Đường dẫn dùng khi chụp minh chứng trên máy em như sau.

```powershell
# Chạy từ thư mục clone CNTTK23E:
cd "./Lê Hải Anh - dtc245200851/Bai6"
git rev-parse --short HEAD
dotnet build ./TaskQueueDemo/TaskQueueDemo.slnx --tl:off
dotnet build ./AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx --tl:off
```

Chạy MessageSender khi chưa mở TaskProcessor, sau đó mở hai terminal riêng cho worker.

```powershell
dotnet run --project ./TaskQueueDemo/src/MessageSender -- 5
dotnet run --project ./TaskQueueDemo/src/TaskProcessor -- --Worker:Name=W1
dotnet run --project ./TaskQueueDemo/src/TaskProcessor -- --Worker:Name=W2
```

Các lệnh worker chạy ở các terminal riêng. Kiểm tra queue bằng lệnh dưới hoặc tab Queues and Streams của trang quản trị.

```powershell
docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged consumers
```

EduSubmit mở terminal API và terminal Grading.Worker riêng.

```powershell
$env:ASPNETCORE_ENVIRONMENT="Development"
dotnet run --project ./AsyncQueueSubmissionSystem/src/Submission.Api --urls http://localhost:5000
```

```powershell
$env:WORKER_NAME="W1"
$env:GRADING_DELAY_SECONDS="2"
dotnet run --project ./AsyncQueueSubmissionSystem/src/Grading.Worker
```

**Cổng trong ảnh là 5016** vì ClinicQueue đang dùng cổng 5000 trên máy em. Để chạy giống ảnh, thay cổng API và @host trong requests.http thành 5016. API hỗ trợ cổng 5000 theo đề khi cổng đó trống. Môi trường Development giúp nhìn rõ BrokerUnreachableException trong phản hồi lỗi PT2.

Grading.Worker in kết quả rồi ACK. GET trạng thái vẫn Processing theo luồng một chiều của Bài 6. SubmissionStore nằm trong bộ nhớ, mất khi API khởi động lại và bộ đếm bắt đầu lại từ 1001. Trong các ảnh, API được mở riêng cho từng ca nên id có thể lặp giữa các ca.

## 2. Ảnh chạy đúng và bảng phá thử

Ảnh được chụp từ các cửa sổ chạy thật trên chính máy em tại commit nguồn **`8ef597c`**. Mỗi ảnh có thao tác, kết quả, thư mục chứa MSSV và kết quả lệnh `git rev-parse --short HEAD`. Ảnh PNG đều dưới 1 MB. Bộ chạy tự động hiển thị lệnh thực thi và các dòng log lấy từ tiến trình thật; những vùng ghi “matching” lọc các dòng log phù hợp. CD2 chụp trang RabbitMQ thật cùng terminal đường dẫn và commit. Có thể nhấn ảnh để mở kích thước đầy đủ.

| Ca và thao tác | Dự đoán | Kết quả thực tế và giải thích | Ảnh |
|---|---|---|---|
| **CD1** — Chạy API và Grading.Worker, nộp bài hợp lệ | API 202, worker chấm và ACK | POST trả 202 kèm Location và Processing. W1 in Da cham submission 1001, score=8 rồi ACK. GET trả 200 Processing vì chưa có vòng phản hồi | ![CD1](anh/CD1.png) |
| **CD2** — Mở RabbitMQ Management, tab Queues and Streams | Thấy demo.task.queue và edusubmit.grading.jobs, có cột Ready/Unacked | Trang quản trị hiển thị hai queue. Sau khi xử lý hết, Ready 0 và Unacked 0. Terminal cạnh trang web có MSSV, hash và lệnh list_queues | ![CD2](anh/CD2.png) |
| **PT1** — POST thiếu answerText khi Grading.Worker đang chạy | API vẫn 202, worker lỗi trước ACK, Unacked 1 | API trả 202. Worker nhận message rồi NullReferenceException tại bước Trim answerText; chưa ACK nên queue có Ready 0, Unacked 1. Nguyên nhân là thiếu kiểm tra answerText ở đầu vào. Cách khắc phục đề xuất là kiểm tra null/rỗng và trả 400 trước publish | ![PT1](anh/PT1.png) |
| **PT2** — docker stop edusubmit-rabbitmq rồi POST | API trả 500 BrokerUnreachableException | POST trả HTTP 500, thân lỗi có RabbitMQ.Client.Exceptions.BrokerUnreachableException và không kết nối được localhost:5672. API phụ thuộc broker để nhận việc. Broker được bật lại sau ca thử | ![PT2](anh/PT2.png) |
| **PT3** — Dừng Grading.Worker giữa lúc chấm rồi bật worker khác | Unacked 1 → Ready 1, worker mới nhận GIAO LAI | PT3a có worker Crash đang giữ bài, Ready 0, Unacked 1. Sau khi dừng trước ACK, PT3b có Ready 1, Unacked 0; Recovered nhận GIAO LAI, chấm score=8 và ACK, cuối cùng queue về 0 | ![PT3a](anh/PT3a.png)<br>![PT3b](anh/PT3b.png) |
| **PT4** — Tắt Grading.Worker, nộp 3 bài rồi bật lại | API 202 ×3, Ready 3; bật worker xử lý hết về 0 | PT4a ghi 3 phản hồi 202 cho id 1001–1003, Ready 3, Unacked 0, Consumers 0. PT4b ghi 3 dòng Da cham và ACK, Ready 0, Unacked 0 | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |

PT1 và PT2 tái hiện đúng hành vi lỗi của ví dụ mà thông báo nộp lại yêu cầu. Trong ứng dụng triển khai thật, cần chặn answerText thiếu, xử lý lỗi broker, timeout và thiết kế chống trùng. Sau PT1, bộ chạy dừng worker rồi loại riêng message hỏng do ca PT1 tạo ra trước khi thực hiện ca tiếp theo. PT3 dùng GRADING_DELAY_SECONDS=300 để đủ thời gian chụp trước ACK; worker Recovered dùng 2 giây.

## 3. Ba câu giải thích

### Câu 1 — Vì sao API trả 202? Luồng gửi và xử lý gồm những gì?

202 Accepted biểu thị đã tiếp nhận việc để xử lý sau. API chờ broker xác nhận nhận message rồi trả submissionId, Processing và statusUrl; API không chờ worker chấm xong. Thời gian chấm 2 giây vẫn ở worker. Lần gửi đầu còn chi phí mở kết nối nên thời gian HTTP phụ thuộc máy và broker.

```mermaid
sequenceDiagram
    participant C as Máy khách
    participant A as Submission.Api
    participant Q as RabbitMQ
    participant W as Grading.Worker
    C->>A: 1. POST bài nộp
    A->>Q: 2. Publish message và nhận confirm
    A-->>C: 3. 202, submissionId, statusUrl
    Q->>W: 4. Giao việc cho worker rảnh
    W->>Q: 5. Chấm xong mới ACK
```

HTTP gửi bài và GET trạng thái là yêu cầu–phản hồi. Queue tách thời điểm gửi và xử lý. Worker có thể nhận việc sớm trong lúc phản hồi HTTP đang được gửi.

### Câu 2 — Worker tắt thì bài ở đâu? Ready, Unacked và ACK có ý nghĩa gì?

Khi broker còn chạy, API vẫn nhận bài và trả 202. Bài ở Ready chờ worker. Ready đếm message chưa được giao, Unacked đếm message đã giao nhưng chưa xác nhận. autoAck=false giữ việc đến khi ACK; chấm xong mới ACK. Worker chết trước ACK khiến message quay lại Ready và có thể được giao lại với cờ Redelivered.

Durable giữ queue và Persistent giữ message khi broker khởi động lại cùng dữ liệu. Sender bật publisher confirms. At-least-once vẫn có thể thực hiện lại tác dụng phụ, cần idempotency trong hệ thống thật. Container trong bài chưa gắn volume, xóa container sẽ xóa dữ liệu của container.

### Câu 3 — Ba worker chia việc thế nào? Notification dùng chung queue có cùng nhận mọi bài không?

Ba worker cùng nghe một queue là competing consumers, mỗi delivery được giao cho một worker. Prefetch 1 giới hạn mỗi worker giữ một việc chưa ACK. 10 bài có thể chia 4/3/3 hoặc cách khác tùy thời điểm và tốc độ, tổng phải đủ 10 id không trùng trong lần chạy bình thường. Khi worker sập trước ACK, bài có thể được giao lại.

Notification nghe cùng grading queue cũng lấy một phần việc và ACK, khiến Grading.Worker không nhận những message đó. Để mọi bên quan tâm đều nhận cùng sự kiện, sau khi chấm phát SubmissionGraded vào fanout exchange rồi tạo queue riêng cho thông báo và nhật ký. Đây là hướng mở rộng ở Bài 7.

## 4. requests.http

File `AsyncQueueSubmissionSystem/requests.http` gồm **11 request**, mỗi request có dòng **`# Mong đợi: ...`** ngay trước request. Mở bằng REST Client trong VS Code. Các ca PT cần chuẩn bị trạng thái worker/broker theo chú thích của từng request.

| Ca | Mong đợi |
|---|---|
| GET / | 200 |
| POST hợp lệ | 202 + Location |
| GET statusUrl | 200 Processing |
| GET id không tồn tại | 404 |
| PT1 thiếu answerText | 202; worker lỗi; Unacked 1 |
| JSON hỏng | 400 |
| Priority 3 | 202; worker in priority=3 |
| Priority 9 | 400 |
| PT2 broker tắt | 500 BrokerUnreachableException |
| PT3 worker dừng trước ACK | 202; Unacked 1 → Ready 1 → GIAO LAI |
| PT4 worker tắt, gửi 3 lần | 202 ×3; Ready 3 → 0 |

![Kiểm tra HTTP và Priority](anh/Requests.png)

## 5. Minh chứng bổ sung TaskQueueDemo và build

MessageSender đã gửi 5 việc, TaskProcessor W1/W2 chia việc và ACK. Contract dùng chung tên demo.task.queue; JSON được gửi dạng UTF-8, Persistent=true. Connection được Host quản lý, cấu hình từ appsettings/biến môi trường/đối số. Bản luyện tập có NACK requeue=true khi tam-thoi, NACK requeue=false khi JSON hong, và priority 3 xử lý trong 1 giây.

![MessageSender và TaskProcessor chạy thật](anh/TaskQueue.png)

![Hai solution build 0 lỗi](anh/BUILD.png)

## 6. Cách tái hiện các ca phá thử

- PT1 — Bật API và một Grading.Worker, gửi request PT1 không có answerText. Chờ worker lỗi rồi xem Unacked 1. Dừng worker và xử lý riêng message hỏng trước ca khác.
- PT2 — Giữ API, dừng riêng container edusubmit-rabbitmq, gửi POST. Chụp 500 và BrokerUnreachableException, sau đó docker start edusubmit-rabbitmq.
- PT3 — Chỉ bật một worker với GRADING_DELAY_SECONDS=300 và WORKER_NAME=Crash. Gửi bài, xem Unacked 1, Ctrl+C dừng worker. Chụp Ready 1, sau đó bật worker với GRADING_DELAY_SECONDS=2 và WORKER_NAME=Recovered. Chụp GIAO LAI và ACK.
- PT4 — Dừng mọi Grading.Worker, gửi ba bài. Chụp Ready 3, Consumers 0. Bật một worker, chờ đủ ba dòng Da cham và ACK, xem queue về 0.

Các ca đã chạy thật và được chụp toàn cửa sổ. Không dùng ảnh của tài liệu giảng viên. Mã commit nguồn trên ảnh là `8ef597c`; commit bổ sung ảnh và README được lưu sau lần chụp trong lịch sử nhánh nộp lại. Chỉ sửa thư mục Lê Hải Anh - dtc245200851/Bai6, không theo dõi bin, obj, .vs.
