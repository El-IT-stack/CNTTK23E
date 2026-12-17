# Bài 6 — Hàng đợi RabbitMQ và Worker Service

**Đàm Văn Việt — dtc245200682**  
Email: dtc245200682@ictu.edu.vn · GitHub: Viet0810  
Môn Phát triển ứng dụng phân tán · Giảng viên: TS. Dương Thu Mây  
Ngày thực hành: **17/12/2026 (UTC+7)**.

Bài làm theo PDF `Bai6_Hang-doi-RabbitMQ-Worker_Bai-giang.pdf`: TaskQueueDemo trang 27–44, EduSubmit trang 48–59, BT1–BT4 trang 60–62 và tiêu chí riêng trang 65. Đây là bài thực hành EduSubmit của môn học; dự án đặt lịch khám nằm trong phần DuAn riêng.

## Cấu trúc và điều kiện chạy

```text
Bai6/
├── TaskQueueDemo/
│   ├── TaskQueueDemo.slnx
│   └── src/{Messaging.Contracts,MessageSender,TaskProcessor}/
├── AsyncQueueSubmissionSystem/
│   ├── AsyncQueueSubmissionSystem.slnx
│   ├── requests.http
│   └── src/{EduSubmit.Contracts,Submission.Api,Grading.Worker,Notification.Worker}/
├── compose.yaml
├── DU-DOAN.md
├── verify.py
├── verify-broker.py
└── evidence/
```

Cần .NET SDK 10, Docker Desktop đang chạy (Linux containers/WSL2), cổng 5672, 15672 và 5000 còn trống. Các project dùng RabbitMQ.Client **7.2.2** đúng phiên bản trong đề. Lần kiểm chứng dùng .NET SDK **10.0.403**, Docker Engine **29.9.2**, RabbitMQ **3.13.7**, Python **3.13** trên Windows. Python chỉ phục vụ kiểm thử tự động; chạy ứng dụng không cần Python.

Mở PowerShell tại thư mục bài, bản làm việc là `D:\ptudpt\bai6`:

```powershell
docker compose up -d --wait
dotnet build TaskQueueDemo/TaskQueueDemo.slnx
dotnet build AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx
```

Truy cập http://localhost:15672, đăng nhập **guest / guest**. Đây là tài khoản broker thực hành trên localhost. Container riêng tên `bai6-rabbitmq`, dữ liệu broker lưu trong volume; `docker compose stop` giữ dữ liệu. Nếu cổng đã có RabbitMQ khác, kiểm tra dịch vụ đó trước khi chạy compose.

## Thực hành TaskQueueDemo

Chưa bật worker, gửi 5 việc:

```powershell
dotnet run --project TaskQueueDemo/src/MessageSender -- 5
```

Trang Queues phải hiện `demo.task.queue`, Ready 5, Unacked 0. Mỗi message có TaskId dùng GUID để tránh trùng khi chạy lại; JSON gồm TaskId, TaskName, Priority và CreatedAt. Sau đó mở hai terminal chạy:

```powershell
dotnet run --project TaskQueueDemo/src/TaskProcessor -- --Worker:Name=W1
```

```powershell
dotnet run --project TaskQueueDemo/src/TaskProcessor -- --Worker:Name=W2
```

Hai worker chia 5 việc, mỗi việc chỉ có một dòng hoàn thành. `BackgroundService` do Generic Host quản lý; connection singleton, một channel cho mỗi consumer. `autoAck:false`, prefetch 1. Thành công mới ACK; JSON/contract hỏng NACK không requeue; lỗi tạm NACK có requeue. Cấu hình tại `TaskProcessor/appsettings.json`, ghi đè bằng `RabbitMQ__HostName`, `Worker__Name`, `Worker__DelaySeconds`, `Worker__PrefetchCount` hoặc đối số dòng lệnh.

Chạy thêm các ca có chủ đích:

```powershell
dotnet run --project TaskQueueDemo/src/MessageSender -- 1 tam-thoi
dotnet run --project TaskQueueDemo/src/MessageSender -- hong
dotnet run --project TaskQueueDemo/src/MessageSender -- 3 gap 3
```

`tam-thoi` mô phỏng lỗi lần nhận đầu, `Redelivered=true` thì làm tiếp; đây là cách tạo lỗi của thí nghiệm, không phải cơ chế đếm retry dùng trong sản phẩm. `hong` gửi JSON hỏng để quan sát NACK. Priority 3 được in trong log, xử lý 1 giây thay vì 2 giây. Sender từ chối count ngoài 1–1000, priority ngoài 1–3 và trả exit code 1 khi nhập sai/kết nối lỗi. Khi Ctrl+C, TaskProcessor in số việc hoàn thành và số lần NACK; việc đang làm chưa ACK được broker giao lại.

![TaskQueueDemo giữ 5 việc](evidence/task-ready5.png)

## Thực hành EduSubmit

Giữ RabbitMQ chạy. Terminal API:

```powershell
dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api -- --urls http://localhost:5000
```

Dùng REST Client mở [requests.http](AsyncQueueSubmissionSystem/requests.http). Tệp có 11 ca: GET gốc, POST đúng, hỏi trạng thái, 404, thiếu answerText, JSON hỏng, priority 3, priority 9, studentId rỗng, assignmentId sai và hướng dẫn tắt broker. Mỗi ca có mã/kết quả mong đợi. Sửa `@submissionId` theo mã nhận thực tế.

Máy khách PowerShell tương đương:

```powershell
$body = @{ assignmentId=1; studentId='dtc245200682'; answerText='Hang doi tach roi producer va consumer ve thoi gian.'; priority=3 } | ConvertTo-Json
$accepted = Invoke-RestMethod http://localhost:5000/api/submissions -Method Post -ContentType application/json -Body $body
$accepted
Invoke-RestMethod ("http://localhost:5000" + $accepted.statusUrl)
```

POST trả **202 Accepted**, có header Location và JSON `submissionId`, `status: Processing`, `statusUrl`. Terminal worker:

```powershell
$env:WORKER_NAME='W1'
dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
```

Worker chấm mô phỏng 2 giây; độ dài câu trả lời ≥80 →10 điểm, ≥40 →8, ≥12 →6, còn lại →3. Log có mã bài, sinh viên, điểm, worker và priority. BT1 thêm `Priority=1` ở cuối cả hai record; API chỉ nhận 1–3, sai trả 400. **Priority chỉ là dữ liệu và lời in, chưa định tuyến theo độ ưu tiên của RabbitMQ**; muốn ưu tiên thực cần khai báo queue có `x-max-priority` và đặt priority trong BasicProperties.

## Luồng 5 bước và giao thức

```mermaid
sequenceDiagram
    participant C as Máy khách
    participant A as Submission.Api :5000
    participant Q as RabbitMQ :5672
    participant W as Grading.Worker
    C->>A: 1. POST JSON bài nộp
    A->>A: 2. Kiểm tra đầu vào, cấp submissionId
    A->>Q: 3. Publish JSON UTF-8 persistent
    Q-->>A: Publisher confirm
    A-->>C: 4. HTTP 202 + Location + statusUrl
    Q->>W: 5. Deliver; worker chấm và ghi log
    W->>Q: ACK sau khi hoàn thành
    C->>A: GET statusUrl
    A-->>C: HTTP 200 Processing
```

REST/HTTP giữa client và API là request–response đồng bộ; API chờ broker xác nhận nhận thông điệp nhưng không chờ chấm. AMQP 0-9-1 từ API qua broker tới worker là luồng việc bất đồng bộ. Producer dùng default exchange `""`, routing key đúng tên queue. Cả hai phía khai báo durable=true, exclusive=false, autoDelete=false; message có Persistent, ContentType, MessageId. Publisher dùng connection lâu dài, channel riêng theo lần gửi và publisher confirms; API trả 503 nếu broker không sẵn sàng trong giới hạn chờ khoảng 5 giây.

**Vì sao 202?** API mới nhận trách nhiệm xử lý, chưa có điểm để trả. 200 với điểm chỉ phù hợp khi chấm xong; thời gian chấm vẫn 2 giây, 202 chỉ chuyển thời gian chờ ra khỏi request HTTP. **Ready** là việc đang chờ giao; **Unacked** là việc đã giao nhưng consumer chưa xác nhận. Worker sập trước ACK thì Unacked trở về Ready và được giao lại.

## Giới hạn của bản thực hành

Theo trang 55 và 69 của đề, luồng Bài 6 là **một chiều**: Grading.Worker chỉ ghi kết quả ra log, không gọi ngược API. GET vẫn trả Processing kể cả sau khi đã chấm. `SubmissionStore` dùng ConcurrentDictionary và Interlocked, chỉ giữ trạng thái trong bộ nhớ; khởi động lại API mất dữ liệu trạng thái và reset bộ cấp mã. Broker bền không làm cho store API tự bền.

NACK requeue có thể lặp mãi nếu lỗi tạm không hết; triển khai thật cần retry giới hạn, backoff và dead-letter queue. ACK bảo đảm at-least-once, có thể chấm lặp nếu sập sau xử lý nhưng trước ACK. Cần lưu kết quả theo khóa công việc và chống trùng. Publisher confirm bị timeout có thể tạo trạng thái không chắc broker đã nhận; lần gửi lại cần idempotency key. Không có giao dịch nguyên tử giữa store API và broker; hệ thống thật cần CSDL/outbox. Các giới hạn này chưa nằm trong yêu cầu bài thực hành.

## Kết quả thực nghiệm

Kết quả cuối cùng và bảng BT2/BT4 được đối chiếu từ `evidence/checks.json`, log từng worker và ảnh trang quản trị. Mục này được cập nhật sau khi hoàn tất chạy kiểm chứng.

## Ôn tập và thảo luận

1. **MEP hàng đợi và RPC:** hàng đợi giữ thông điệp giữa producer và consumer; hai bên không phải cùng hoạt động. RPC yêu cầu bên được gọi đang chạy và người gọi thường chờ kết quả.
2. **Ba hạn chế đồng bộ:** liên kết thời gian → queue giữ việc khi worker tắt; tải đột biến → queue đệm rồi worker xử lý theo năng lực; tác vụ dài → trả 202, xử lý nền.
3. **Competing consumers:** nhiều worker chung queue chia việc. Không lỗi thì một bài một worker; sập trước ACK có thể giao lại, do đó không khẳng định exactly-once.
4. **ACK:** autoAck=false để broker giữ trách nhiệm theo dõi việc chưa xong. ACK sau xử lý; NACK requeue=false cho dữ liệu hỏng; requeue=true cho lỗi tạm. Exactly-once cần thêm xử lý chống trùng ở ứng dụng.
5. **202 và 200:** 202 là đã nhận, việc chưa hoàn thành; 200 khi đọc trạng thái hay khi đã có kết quả đồng bộ. Client dùng Location/statusUrl để hỏi lại, hiểu đúng giới hạn Processing của Bài 6.
6. **Luồng đầy đủ:** client HTTP POST → API validate/cấp mã → JSON/UTF-8 qua AMQP → queue → một worker chấm → ACK. HTTP POST/GET là đồng bộ; chấm nền tách khỏi request.
7. **Báo kết quả bằng API hay sự kiện:** gọi PUT kết quả làm được ngay nhưng worker phải biết API và retry khi API tắt. Sự kiện SubmissionGraded qua fanout tách các dịch vụ, giữ kết quả cho consumer tắt và thêm bên nghe không sửa worker; đây là hướng Bài 7.
8. **Hàng nghìn bài tồn:** tăng worker theo năng lực CPU/bộ nhớ và theo dõi queue age. Giữ việc của bài nộp đã nhận trước hạn; giới hạn tiếp nhận/backpressure có thông báo rõ, không âm thầm bỏ bài khi queue đầy. Priority chỉ dùng khi có chính sách công bằng.

| Tiêu chí | REST nội bộ | gRPC | Hàng đợi |
|---|---|---|---|
| MEP | Request–response | Request–response, streaming | Bất đồng bộ |
| Người gọi chờ | Có | Có | Chờ broker nhận, không chờ chấm |
| Bên xử lý tắt | Lỗi | Unavailable | Việc đợi worker; broker vẫn phải chạy |
| Mở rộng | Load balancer | Load balancer | Thêm competing consumers |
| Hợp đồng/tách rời | HTTP/JSON và endpoint | Chung proto và endpoint | Chung message và tên queue |
| Vận hành | Đơn giản | HTTP/2, sinh mã | Broker, persistence, ACK, retry |

## Tự chạy kiểm chứng

Đóng các API/worker đang chạy bằng Ctrl+C; hai queue của bài cần rỗng và không còn consumer. Script từ chối chạy nếu có việc tồn, không tự purge. `verify.py` mở/dừng riêng các tiến trình kiểm thử của nó; khởi động RabbitMQ trước.

```powershell
python -m pip install playwright
python verify.py
python verify-broker.py
```

Playwright chỉ để chụp ảnh trang RabbitMQ bằng Microsoft Edge cài trên Windows. Nếu chưa cài Playwright, kiểm tra logic vẫn chạy nhưng bỏ chụp ảnh. Có thể chụp thủ công trên trang 15672. `verify-broker.py` chủ động dừng rồi bật lại **riêng container bai6-rabbitmq**, dùng để kiểm tra 503 và việc persistent tồn tại sau restart; không chạy khi chương trình khác đang cần broker này.

## Nhật ký và Git/PR

Đã ghi dự đoán trước tại [DU-DOAN.md](DU-DOAN.md), tạo hai solution và hợp đồng, triển khai sender, BackgroundService ACK/NACK, API 202/validate, Grading.Worker, Notification.Worker, requests và bộ kiểm chứng theo các commit thực tế. Có hơn 8 commit, không ghi lùi thời gian. `.gitignore` loại bin/obj, PDF đề, file trích đề và thư mục chuẩn bị nộp.

Nhánh nộp dự kiến `bai6-dtc245200682`; đường dẫn `Đàm Văn Việt - dtc245200682/Bai6/`; tiêu đề PR `Bai6 - dtc245200682 - Đàm Văn Việt`. Phải dùng lịch sử áp dưới đường dẫn này trên main repo lớp, không push nguyên root bài vào repo lớp. Trạng thái push/PR chỉ được xác nhận khi có biên nhận thực tế.
