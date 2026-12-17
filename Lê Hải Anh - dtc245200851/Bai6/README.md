# Bài 6 — RabbitMQ và Worker

Lê Hải Anh — dtc245200851

## Nội dung đã làm

- TaskQueueDemo gồm Messaging.Contracts, MessageSender và TaskProcessor theo bước 1–8.
- AsyncQueueSubmissionSystem gồm EduSubmit.Contracts, Submission.Api và Grading.Worker theo phần 3.
- BT1 có Priority mặc định 1 ở cuối record, nhận 1–3, ngoài phạm vi trả 400.
- BT2 chạy ba worker và gửi 10 bài, kết quả thực tế trong nhật ký bên dưới.
- BT3 dừng worker trước ACK, quan sát Ready/Unacked và GIAO LAI.
- BT4 có Notification.Worker dùng riêng cho thí nghiệm nghe chung queue.
- requests.http có 10 ca, bảng phá thử và hướng dẫn minh chứng.

Hai solution có tổng cộng 7 project, gồm project Notification.Worker cho BT4. Cả hai đã build 0 warning, 0 lỗi. Tất cả worker do bộ kiểm tra tạo đã dừng, RabbitMQ còn chạy để tiếp tục thực hành.

## Chuẩn bị và cổng

RabbitMQ container edusubmit-rabbitmq dùng AMQP 5672 và Management 15672. Đăng nhập http://localhost:15672 bằng guest / guest.

```powershell
docker start edusubmit-rabbitmq
```

Nếu máy chưa có container, tạo một lần bằng lệnh sau.

```powershell
docker run -d --name edusubmit-rabbitmq -p 127.0.0.1:5672:5672 -p 127.0.0.1:15672:15672 rabbitmq:3-management
```

Container được giữ sau khi dừng để thực hành lại. Thử stop/start cùng container giữ được persistent message trong durable queue. Xóa container sẽ xóa dữ liệu chưa gắn volume.

Trên máy thực hành, ClinicQueue đang dùng cổng 5000. Vì vậy các lệnh minh chứng dưới đây chạy Bài 6 trên 5016. Theo đề, khi 5000 trống có thể thay 5016 bằng 5000. Trong AsyncQueueSubmissionSystem/requests.http, sửa @host tương ứng. File để sẵn 5000 theo đề.

## Chạy và build

Trong mỗi terminal mới, chuyển vào thư mục BAI_6.

```powershell
cd "C:UsersWindowsDesktopCNTT K23EBAI_6"
dotnet build .TaskQueueDemoTaskQueueDemo.slnx --tl:off
dotnet build .AsyncQueueSubmissionSystemAsyncQueueSubmissionSystem.slnx --tl:off
```

TaskQueueDemo dùng một producer console và consumer BackgroundService. Mỗi worker có connection singleton, channel riêng, cấu hình HostName/Name/DelaySeconds/PrefetchCount từ appsettings, biến môi trường hoặc đối số. Queue demo.task.queue durable, message Persistent, autoAck=false và prefetch=1. Sender có publisher confirms. Tình huống tam-thoi được NACK một lần rồi xử lý khi broker giao lại, JSON hong bị NACK không requeue. Priority 3 của bài luyện tập TaskQueueDemo được xử lý 1 giây.

EduSubmit dùng queue edusubmit.grading.jobs, default exchange và routing key bằng tên queue. API dùng lại một connection/channel, khóa bằng SemaphoreSlim để các request đồng thời không publish chồng trên channel. API đợi publisher confirm trước 202, timeout gửi tối đa 10 giây. Lần gửi sau xây lại connection nếu connection cũ đã đóng. Kết nối được giải phóng khi ứng dụng dừng.

Publisher confirm xác nhận broker nhận việc, chưa phải kết quả chấm. Khi broker lỗi, bản này trả 503 có submissionId thay cho 500 không xử lý trong code minh họa. Trạng thái Processing có thể còn trong bộ nhớ nếu publish không được xác nhận, vì mất kết nối tại ranh giới confirm có thể không xác định được broker đã nhận hay chưa. Cần idempotency và transactional outbox/CSDL để hoàn thiện hệ thống thật. Bản thực hành không tự retry HTTP hoặc nhận là đã xử lý xong.

API kiểm tra thiếu studentId/answerText và assignmentId không dương trước khi publish. Priority chỉ truyền và in ra, chưa làm thứ tự ưu tiên ở broker. Dịch vụ mở rộng đúng BT1 theo PDF.

## Luồng năm bước

```mermaid
sequenceDiagram
    participant C as Máy khách
    participant A as Submission.Api
    participant Q as RabbitMQ
    participant W as Grading.Worker
    C->>A: 1. POST bài nộp
    A->>Q: 2. Publish GradingJobMessage, chờ confirm
    A-->>C: 3. 202 + submissionId + statusUrl
    Q->>W: 4. Giao việc cho một worker
    W->>Q: 5. Chấm xong mới ACK
```

HTTP gửi bài và GET trạng thái là yêu cầu–phản hồi. Queue tách thời điểm gửi và xử lý. Worker có thể nhận việc rất sớm, trước cả khi máy khách thấy HTTP 202, nhưng API không đợi thời gian chấm.

Theo luồng một chiều của Bài 6, worker in điểm và ACK. GET status vẫn Processing sau khi chấm vì chưa có đường cập nhật kết quả. Phần phản hồi bằng sự kiện được học ở Bài 7. Không dùng trạng thái Processing để kết luận worker chưa xử lý, phải đối chiếu log.

## Ready, Unacked và độ tin cậy

- Ready là việc đang chờ giao.
- Unacked là việc đã giao nhưng chưa được worker xác nhận.
- autoAck=false giữ thông điệp cho tới khi ACK. Worker chết trước ACK làm thông điệp quay lại Ready.
- Prefetch 1 giới hạn mỗi worker giữ một việc chưa ACK, giúp nhiều worker chia việc.
- Durable bảo toàn queue, Persistent bảo toàn message khi restart cùng broker còn dữ liệu.
- At-least-once có thể giao lại. Tác dụng phụ cần idempotent để tránh thực hiện trùng.
- Tổng việc mỗi worker có thể khác nhau giữa các lần chạy, không hứa trước 3/3/4.

SubmissionStore dùng ConcurrentDictionary và Interlocked cấp id từ 1001 trong một tiến trình. Dữ liệu và bộ đếm mất khi API khởi động lại, id có thể dùng lại khi queue cũ còn việc. Bản thực hành chưa có CSDL và chống trùng bền vững. Queue message chứa đủ dữ liệu để worker tự chấm mà không gọi lại API.

## Hướng dẫn chụp ảnh theo thứ tự

Lưu trong BAI_6/anh. Chụp cả lệnh và kết quả rõ chữ. Khi nhận ảnh thật, chèn vào README bằng cú pháp `![Mô tả](anh/ten-anh.png)`.

### Ảnh 1 — Build hai solution

Chạy hai lệnh build ở trên. Chụp từng kết quả 0 Error(s), lưu task1-build.png và edusubmit-build.png.

### Ảnh 2 — TaskQueueDemo Ready 5

Đảm bảo mọi TaskProcessor đã dừng bằng Ctrl+C. Gửi 5 việc.

```powershell
dotnet run --project .TaskQueueDemosrcMessageSender -- 5
docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged consumers
```

Chụp lệnh gửi và dòng demo.task.queue có Ready 5, Unacked 0, hoặc trang Queues ở Management. Lưu task1-ready5.png. Nếu queue còn việc của lần trước, cần để worker xử lý hết trước rồi dừng worker và làm lại.

### Ảnh 3 — TaskQueueDemo hai worker và ACK

Mở hai terminal riêng, mỗi terminal chạy một lệnh.

```powershell
dotnet run --project .TaskQueueDemosrcTaskProcessor -- --Worker:Name=W1
dotnet run --project .TaskQueueDemosrcTaskProcessor -- --Worker:Name=W2
```

Chụp hai terminal có Xong TASK... -> ack và queue về 0. Lưu task1-workers.png.

Ở terminal khác, khi hai worker vẫn chạy, gửi lỗi tạm và lỗi JSON.

```powershell
dotnet run --project .TaskQueueDemosrcMessageSender -- 1 tam-thoi
dotnet run --project .TaskQueueDemosrcMessageSender -- hong
dotnet run --project .TaskQueueDemosrcMessageSender -- 3 gap 3
```

Chụp NACK requeue=true, GIAO LAI và ACK vào task1-requeue.png. Chụp Thong diep hong, requeue=false vào task1-hong.png. Có thể chụp thêm uu tien 3, xu ly 1s vào task1-priority.png. Sau đó Ctrl+C dừng hai worker.

### Ảnh 4 — EduSubmit nhận bài khi worker tắt

Terminal API chạy lệnh sau và giữ chạy.

```powershell
dotnet run --project .AsyncQueueSubmissionSystemsrcSubmission.Api --urls http://localhost:5016
```

Terminal gửi bài, khi chưa bật Grading.Worker, chạy ba lần POST và hiển thị số Ready.

```powershell
1..3 | ForEach-Object {
    Invoke-WebRequest -Method Post -Uri http://localhost:5016/api/submissions -ContentType 'application/json' -Body '{"assignmentId":1,"studentId":"SV001","answerText":"RabbitMQ giu viec de worker cham bai sau."}' | Select-Object StatusCode,Content,Headers
}
docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged consumers
```

Chụp HTTP 202, Location/statusUrl và edusubmit.grading.jobs Ready 3, Unacked 0. Lưu edusubmit-202-ready3.png. Queue mặc định đang rỗng sau kiểm tra, nhưng có thể có việc mới nếu đã chạy thêm.

### Ảnh 5 — Grading.Worker chấm bài tồn

Terminal mới chạy worker, giữ chạy.

```powershell
$env:WORKER_NAME="W1"
$env:GRADING_DELAY_SECONDS="2"
dotnet run --project .AsyncQueueSubmissionSystemsrcGrading.Worker
```

Chụp ba dòng Da cham submission, điểm, student, priority và ACK. Lưu edusubmit-worker.png.

### Ảnh 6 — requests.http và BT1

Mở AsyncQueueSubmissionSystem/requests.http bằng REST Client. Sửa @host thành http://localhost:5016. Chạy lần lượt các ca, riêng ca 10 cần làm sau cùng và dừng broker theo ghi chú.

Chụp các phản hồi 202, GET status 200 Processing, id lạ 404, thiếu answerText 400, JSON hỏng 400. Lưu edusubmit-http-202.png, edusubmit-http-status.png, edusubmit-http-404.png, edusubmit-http-thieu.png, edusubmit-http-json.png.

Ca 7 priority 3 trả 202, worker in priority=3. Ca 8 priority 9 trả 400. Lưu edusubmit-priority3.png và edusubmit-priority9.png, chụp cùng log worker nếu được.

### Ảnh 7 — BT2 ba worker, mười bài

Chờ queue hết việc. Ctrl+C dừng worker W1 cũ. Mở ba terminal riêng, mỗi terminal đặt tên và chạy một worker.

```powershell
$env:WORKER_NAME="W1"
$env:GRADING_DELAY_SECONDS="2"
dotnet run --project .AsyncQueueSubmissionSystemsrcGrading.Worker
```

Hai terminal còn lại dùng cùng lệnh nhưng thay W1 thành W2, W3. Terminal gửi chạy 10 bài.

```powershell
1..10 | ForEach-Object {
    $body = @{assignmentId=1;studentId="BT2-$_";answerText="RabbitMQ chia viec cho ba worker.";priority=1} | ConvertTo-Json
    Invoke-RestMethod -Method Post -Uri http://localhost:5016/api/submissions -ContentType 'application/json' -Body $body
}
```

Chụp log ba worker, lưu bt2-ba-worker.png hoặc bt2-w1.png, bt2-w2.png, bt2-w3.png. Ghi id thực tế vào bảng, mỗi id xuất hiện ở một worker. Chờ hết 10 bài và dừng cả ba bằng Ctrl+C.

### Ảnh 8 — BT3 giao lại trước ACK

Chỉ mở một worker xử lý chậm.

```powershell
$env:WORKER_NAME="Crash"
$env:GRADING_DELAY_SECONDS="30"
dotnet run --project .AsyncQueueSubmissionSystemsrcGrading.Worker
```

Ở terminal gửi, POST một bài.

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:5016/api/submissions -ContentType 'application/json' -Body '{"assignmentId":1,"studentId":"BT3","answerText":"Thu giao lai truoc khi ACK."}'
docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged
```

Khi worker hiện Nhan #..., chụp Unacked 1 trước khi hết 30 giây, lưu bt3-unacked.png. Ctrl+C dừng worker rồi chạy lại lệnh list_queues, chụp Ready 1, Unacked 0 vào bt3-ready.png.

Chạy worker trở lại với delay 2 giây.

```powershell
$env:WORKER_NAME="Recovered"
$env:GRADING_DELAY_SECONDS="2"
dotnet run --project .AsyncQueueSubmissionSystemsrcGrading.Worker
```

Chụp GIAO LAI, Da cham, ACK vào bt3-giao-lai.png. Dừng worker sau khi xong.

### Ảnh 9 — BT4 Notification nghe chung queue

Mở một Grading.Worker, giữ chạy. Terminal khác chạy Notification chỉ trong thí nghiệm này.

```powershell
dotnet run --project .AsyncQueueSubmissionSystemsrcNotification.Worker
```

Gửi bốn bài từ terminal khác.

```powershell
1..4 | ForEach-Object {
    $body = @{assignmentId=1;studentId="BT4-$_";answerText="Thu hai loai consumer."} | ConvertTo-Json
    Invoke-RestMethod -Method Post -Uri http://localhost:5016/api/submissions -ContentType 'application/json' -Body $body
}
```

Chụp log Grading và Notification cho thấy chúng nhận các id khác nhau, lưu bt4-chung-queue.png. Sau khi thử, Ctrl+C dừng Notification và Grading để các lần gửi tiếp được chấm bình thường.

### Ảnh 10 — Broker tắt

Giữ API chạy, dừng các worker. Dừng riêng broker của Bài 6.

```powershell
docker stop edusubmit-rabbitmq
```

Chạy request số 10, chụp phản hồi 503 và lỗi broker vào edusubmit-broker-tat.png. Khởi động lại ngay sau thí nghiệm.

```powershell
docker start edusubmit-rabbitmq
```

## Kết quả BT2 và BT4 chạy thực tế

| Worker | Id đã chấm và ACK | Số bài |
|---|---|---|
| W1 | 1010, 1012, 1015, 1018 | 4 |
| W2 | 1009, 1013, 1016 | 3 |
| W3 | 1011, 1014, 1017 | 3 |


Xem các dòng BT2 trong nhật ký bên dưới để biết từng id và worker đã nhận. Tất cả 10 id là duy nhất và tổng bằng 10. Cách chia có thể khác ở lần chụp của người học.

BT4 đã chạy Grading và Notification cùng queue, các tập id nhận rời nhau. Notification ACK việc vừa lấy nên Grading không nhận những việc đó. Một queue là chia việc. Muốn cả hai cùng nhận sự kiện, sau khi chấm phát SubmissionGraded vào fanout exchange, tạo queue riêng cho thông báo và queue riêng cho nhật ký. Đây là thiết kế phần sự kiện của Bài 7.

## Trả lời câu hỏi

1. Vì sao 202 — API đã nhận và xếp việc, kết quả chấm chưa có. Việc chấm vẫn mất 2 giây, thời gian chờ HTTP giảm vì API không đợi worker.
2. Worker tắt — khi broker còn chạy, API vẫn nhận việc. Message nằm Ready, worker bật lại nhận tiếp. Durable, Persistent và publisher confirms giúp broker giữ và xác nhận việc.
3. Ba worker — competing consumers chia mỗi delivery cho một worker. Nếu worker chết trước ACK, broker giao lại. Đó là ít nhất một lần, không đảm bảo tác dụng phụ đúng một lần.
4. MEP — put publish thông điệp, notify đăng ký consumer ReceivedAsync, poll BasicGet hỏi thử. Worker trong bài dùng notify.
5. Ba hạn chế đồng bộ — phải chạy cùng thời điểm, khó hấp thụ tải đột biến, request chờ việc dài. Queue tách thời gian, giữ backlog, worker xử lý theo năng lực.
6. Báo kết quả — worker gọi PUT API dễ làm nhưng phụ thuộc ngược. Phát sự kiện fanout tách hơn và thêm bên nghe mà không sửa worker, cần broker và consumer kết quả.
7. Tồn hàng nghìn bài — thêm worker theo CPU và giới hạn tài nguyên, dùng prefetch, giám sát độ sâu queue, backpressure và giới hạn tốc độ nhận. Priority thật cần cấu hình queue riêng, trường Priority hiện tại chỉ in.

| Tiêu chí | REST nội bộ | gRPC | Hàng đợi |
|---|---|---|---|
| MEP | Yêu cầu–phản hồi | RPC, streaming | Bất đồng bộ |
| Bên gọi chờ kết quả | Có | Có | Không đợi xử lý |
| Bên nhận tắt | Lỗi request | Unavailable | Việc chờ broker |
| Mở rộng | Load balancer | Load balancer | Thêm worker |
| Hợp đồng | URI + JSON | proto | Tên queue + message |
| Phù hợp | Đọc tài nguyên ngay | RPC nội bộ cần kết quả | Chấm bài dài, email |

## Bảng phá thử

Các dự đoán đã được đặt trong chương trình kiểm tra trước khi đối chiếu kết quả. Bảng chỉ ghi các ca đã chạy thật.

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| Thiếu answerText | 400, không enqueue | 400, số message không tăng | Kiểm tra input trước publish |
| Priority 9 hoặc 0 | 400 | 400 | BT1 chỉ nhận 1–3 |
| JSON hỏng | 400 | 400 | Minimal API không bind được |
| Worker tắt, gửi 3 bài | 202 và Ready 3 | 202, Ready 3 | Broker giữ việc |
| Kill worker trước ACK | Ready 1 rồi giao lại | Unacked 1 → Ready 1 → GIAO LAI | Manual ACK |
| Notification nghe chung queue | Chia nhau | Id Grading và Notification rời nhau | Competing consumers |
| Tắt RabbitMQ rồi POST | 503 trong timeout | 503 | API chưa xác nhận publish |
| Stop/start RabbitMQ có việc tồn | Persistent còn | Việc vẫn Ready, chấm được | Durable queue, Persistent message |

## Nhật ký chạy thật

### TaskQueueDemo

```text
[08:32:24.665] Da gui TASK-0001: Cham bai 1 (uu tien 1, 107 byte)
[08:32:24.682] Da gui TASK-0002: Cham bai 2 (uu tien 1, 107 byte)
[08:32:24.685] Da gui TASK-0003: Cham bai 3 (uu tien 1, 107 byte)
[08:32:24.688] Da gui TASK-0004: Cham bai 4 (uu tien 1, 107 byte)
[08:32:24.690] Da gui TASK-0005: Cham bai 5 (uu tien 1, 107 byte)
Xong. Da dua 5 cong viec vao 'demo.task.queue' tai localhost. Khong cho ai xu ly!

Before consumers: Ready=5, Unacked=0
Two workers processed five jobs; both received work.
[08:32:40.158] Da gui TASK-0001: tam-thoi 1 (uu tien 1, 107 byte)
Xong. Da dua 1 cong viec vao 'demo.task.queue' tai localhost. Khong cho ai xu ly!

Temporary failure NACK/requeue then redelivery ACK: PASS
Da gui thong diep hong de thu nack requeue=false.

Malformed JSON NACK without requeue: PASS
[08:32:46.667] Da gui TASK-0001: gap 1 (uu tien 3, 102 byte)
Xong. Da dua 1 cong viec vao 'demo.task.queue' tai localhost. Khong cho ai xu ly!

Priority 3 handled in 1 second; final Ready=0, Unacked=0: PASS

```

### EduSubmit và BT1–BT4

```text
REST GET=200, POST=202 + Location, GET status=200 Processing, missing id=404; invalid/missing answerText/priority/JSON=400; no invalid jobs published. PASS
Worker stopped: Ready=3, Unacked=0. IDs=[1001, 1002, 1003]; HTTP timings ms=[2203.0, 0.0, 32.0]
Worker restarted: completed all 3 pending jobs; final queue empty. PASS
BT1: priority default=1, priority=3 printed; 9/0 rejected; score boundaries after Trim 3/6/8/10 verified. PASS
BT2 Grading.Worker-W1: [1010, 1012, 1015, 1018]
BT2 Grading.Worker-W2: [1009, 1013, 1016]
BT2 Grading.Worker-W3: [1011, 1014, 1017]
BT3 before kill: id=1019, Ready=0, Unacked=1
BT3 after kill: Ready=1, Unacked=0
BT3 id=1019: replacement saw GIAO LAI then ACK. PASS
BT4 grading=[1021], notification=[1020, 1022, 1023]; disjoint consumers, NOT broadcast. PASS
Broker stopped -> HTTP 503 after 4094 ms. Bounded publication timeout. PASS
Persistent job id=1024 survived RabbitMQ stop/start. PASS
FINAL: Ready=0, Unacked=0; test workers stopped; API remains textbook one-way Processing.
```

## Git và minh chứng còn bổ sung

Code, tài liệu và requests.http được lưu trên nhánh riêng nop-bai6, chỉ trong Lê Hải Anh - dtc245200851/Bai6. Không theo dõi bin và obj. Ảnh minh chứng đã được bổ sung ở cuối tài liệu, cùng nhật ký chạy thật.

## Ảnh minh chứng đã bổ sung

Các ảnh dưới đây gồm ảnh người học cung cấp và ảnh tự chụp từ cửa sổ PowerShell trong lần chạy lại thực tế. Bộ chạy minh chứng thực thi dotnet, HTTP và docker, hiển thị lệnh và phản hồi thật. Những khung ghi “matching” hiển thị các dòng log phù hợp lấy từ tiến trình worker thật. Lệnh chạy thủ công tương đương đã có trong phần hướng dẫn phía trên.

API dùng cổng 5016 vì cổng 5000 đang được ClinicQueue sử dụng. Mỗi tình huống mở API riêng nên bộ đếm id có thể bắt đầu lại từ 1001. Ảnh BT3 dùng delay 300 giây để có đủ thời gian chụp trạng thái trước ACK.

### Build TaskQueueDemo

Ba project build thành công, 0 warning và 0 lỗi.

![Build TaskQueueDemo](anh/task1-build.png)

### Build EduSubmit

Bốn project, gồm Notification.Worker của BT4, build thành công.

![Build EduSubmit](anh/edusubmit-build.png)

### Gửi 5 việc

Ảnh người học đã cung cấp khi demo.task.queue có Ready 5, Unacked 0.

![Gửi 5 việc](anh/task1-ready5.jpg)

### Hai TaskProcessor chia việc

W1 và W2 nhận và ACK các việc khác nhau, hàng đợi về 0.

![Hai TaskProcessor chia việc](anh/task1-workers.png)

### ACK và NACK

Lỗi tạm được NACK requeue=true, nhận GIAO LAI rồi ACK. JSON hỏng bị NACK requeue=false.

![ACK và NACK](anh/task1-requeue.png)

### Priority trong TaskQueueDemo

Việc ưu tiên 3 được worker xử lý 1 giây theo bài luyện tập.

![Priority trong TaskQueueDemo](anh/task1-priority.png)

### EduSubmit trả 202 khi worker chưa chạy

Ba POST trả 202 kèm Location, queue có Ready 3 và Unacked 0.

![EduSubmit trả 202 khi worker chưa chạy](anh/edusubmit-202-ready3.png)

### Worker chấm bài tồn

Grading.Worker chấm và ACK đủ ba bài đã nằm chờ.

![Worker chấm bài tồn](anh/edusubmit-worker.png)

### Các yêu cầu HTTP

GET gốc 200, POST 202, GET trạng thái 200 Processing và id không tồn tại 404.

![Các yêu cầu HTTP](anh/edusubmit-http.png)

### BT1 và dữ liệu sai

Priority 3 được chấm, priority 9 trả 400. Thiếu answerText và JSON hỏng cũng trả 400.

![BT1 và dữ liệu sai](anh/edusubmit-priority.png)

### BT2 — Ba worker, mười bài

Lần chụp này W1 nhận 1001,1004,1007,1010; W2 nhận 1002,1005,1008; W3 nhận 1003,1006,1009. Tổng 10 id khác nhau. API đã được khởi động lại nên id bắt đầu lại từ 1001.

![BT2 — Ba worker, mười bài](anh/bt2-ba-worker.png)

### BT3 — Trước khi dừng worker

Worker đang chấm với delay 300 giây để chụp, queue có Unacked 1. Đây là truy vấn thực hiện trước khi bộ chạy dừng worker.

![BT3 — Trước khi dừng worker](anh/bt3-unacked.png)

### BT3 — Sau khi dừng trước ACK

Cùng message quay lại Ready 1, Unacked 0.

![BT3 — Sau khi dừng trước ACK](anh/bt3-ready.png)

### BT3 — Worker khác nhận lại

Worker Recovered nhận GIAO LAI, chấm xong rồi ACK.

![BT3 — Worker khác nhận lại](anh/bt3-giao-lai.png)

### BT4 — Notification nghe chung queue

Log thật cho thấy Grading và Notification nhận những id khác nhau từ cùng queue.

![BT4 — Notification nghe chung queue](anh/bt4-chung-queue.png)

### Broker tắt

Dừng riêng edusubmit-rabbitmq, HTTP trả 503. Broker được khởi động lại sau thí nghiệm.

![Broker tắt](anh/edusubmit-broker-tat.png)
