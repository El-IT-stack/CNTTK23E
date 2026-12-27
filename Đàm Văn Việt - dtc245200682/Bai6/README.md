# Bài 6 — RabbitMQ và Worker Service (nộp lại)

Đàm Văn Việt — **dtc245200682**  
Email Git: dtc245200682@ictu.edu.vn · GitHub: Viet0810  
Môn Phát triển ứng dụng phân tán · Giảng viên: TS. Dương Thu Mây  
Ngày chạy kiểm chứng: 17/12/2026. Hạn nộp lại theo thông báo: **21:00 ngày 17/12/2026**.

Nhánh nộp lại: `bai6-nop-lai-dtc245200682`. Chỉ sửa `Đàm Văn Việt - dtc245200682/Bai6/`.
PR cũ [#287](https://github.com/PTUDPTK23/CNTTK23E/pull/287) đã được giảng viên merge, trạng thái closed; không còn PR cũ đang mở cần đóng. PR nộp lại hiện tại: [#383](https://github.com/PTUDPTK23/CNTTK23E/pull/383), tiếp tục từ PR #339 đã đóng. Ngày 27/12/2026: gộp main, khôi phục 32 tệp minh chứng cũ theo yêu cầu review; giữ nguyên mã nguồn và minh chứng nộp lại. Biên nhận xem [GIT-STATUS.md](GIT-STATUS.md).

## Dự án và điều kiện chạy

Cần .NET SDK 10, Docker Desktop Linux containers; để chạy kiểm thử và chụp lại ảnh cần Python 3, Playwright (`python -m pip install playwright`) và Microsoft Edge.
Cổng: API 5000, AMQP 5672, RabbitMQ Management 15672. Management đăng nhập guest/guest trong môi trường thực hành cục bộ.

| Chương trình | Vai trò |
|---|---|
| TaskQueueDemo/src/MessageSender | Console gửi công việc JSON |
| TaskQueueDemo/src/TaskProcessor | Worker Service, prefetch=1, ACK/NACK thủ công |
| AsyncQueueSubmissionSystem/src/Submission.Api | Nhận bài, trả 202, cung cấp URL trạng thái |
| AsyncQueueSubmissionSystem/src/Grading.Worker | Nhận việc, chấm mô phỏng, ghi log, ACK |

Ngoài bốn chương trình chính còn hai thư viện Messaging.Contracts, EduSubmit.Contracts và Notification.Worker để thực hiện BT4.
Priority là trường cuối record, mặc định 1 để tương thích máy khách cũ; nhận 1–3, ngoài khoảng trả 400. Bài này chỉ in priority, chưa cấu hình `x-max-priority` để xếp thứ tự thật.

Mở PowerShell tại thư mục có MSSV:

```powershell
cd 'D:\ptudpt\bai6-resubmit\Đàm Văn Việt - dtc245200682\Bai6'
docker compose up -d --wait
dotnet build TaskQueueDemo/TaskQueueDemo.slnx
dotnet build AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx
```

Gửi khi worker chưa bật, quan sát queue Ready, sau đó mở cửa sổ worker:

```powershell
dotnet run --project TaskQueueDemo/src/MessageSender -- 5
dotnet run --project TaskQueueDemo/src/TaskProcessor -- --Worker:Name=W1
```

Có thể mở worker thứ hai với `--Worker:Name=W2`. Thử lỗi tạm: sender `-- 1 tam-thoi`; JSON hỏng: `-- hong`. Lỗi tạm lần đầu NACK requeue=true, lần nhận lại ACK; JSON hỏng NACK requeue=false. Sender từ chối số lượng ngoài 1–1000, priority ngoài 1–3 và trả mã thoát 1 khi không kết nối được broker.

EduSubmit: mở API và worker ở hai cửa sổ riêng:

```powershell
dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api -- --urls http://localhost:5000
```

```powershell
$env:WORKER_NAME='W1'
dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
```

Mở [requests.http](AsyncQueueSubmissionSystem/requests.http) trong REST Client. Có **11 ca**: GET gốc 200, POST đúng 202, hỏi trạng thái 200, 404, thiếu answerText 400, JSON hỏng 400, priority 3 được 202, priority 9 được 400, studentId trắng 400, assignmentId=0 được 400, broker tắt được 503. Mỗi ca có dữ liệu vào và kết quả mong đợi; thay `@submissionId` bằng mã vừa nhận.

Ví dụ PowerShell tương đương:

```powershell
$body = @{ assignmentId=1; studentId='dtc245200682'; answerText='Hang doi tach roi producer va consumer ve thoi gian.'; priority=3 } | ConvertTo-Json
$accepted = Invoke-RestMethod http://localhost:5000/api/submissions -Method Post -ContentType application/json -Body $body
$accepted
Invoke-RestMethod ('http://localhost:5000' + $accepted.statusUrl)
```

Worker chấm mô phỏng 2 giây; câu trả lời từ 80/40/12 ký tự lần lượt được 10/8/6 điểm, ngắn hơn được 3 điểm.

## Ba câu giải thích

**1. Vì sao 202, và bất đồng bộ ở đâu?** API chỉ xác nhận đã nhận trách nhiệm sau khi broker xác nhận publish, chưa có điểm, nên trả 202 Accepted cùng Location/statusUrl. Client–API vẫn dùng HTTP request/response; phần chấm chạy sau qua AMQP. Queue không làm một bài chấm 2 giây nhanh hơn, mà tách thời gian sống của producer và consumer, đệm tải và đưa việc dài ra khỏi request.

```mermaid
sequenceDiagram
    participant C as Client
    participant A as Submission.Api
    participant Q as RabbitMQ
    participant W as Grading.Worker
    C->>A: 1. POST bài nộp
    A->>A: 2. Kiểm tra dữ liệu, cấp mã bài
    A->>Q: 3. Publish JSON vào queue, chờ confirm
    A-->>C: 4. 202 + Location + statusUrl
    Q->>W: 5. Giao việc, chấm rồi ACK
```

Default exchange có tên rỗng, routing key bằng tên queue. Hai bên khai báo queue durable và publish message Persistent=true. Broker vẫn phải chạy khi API nhận bài; broker không truy cập được thì API trả 503 trong thời hạn chờ.

**2. Ready/Unacked và ACK có nghĩa gì?** Ready là việc đang chờ giao, Unacked là việc đã giao nhưng worker chưa xác nhận. `autoAck:false`, xử lý xong mới ACK; prefetch=1 giới hạn mỗi consumer giữ một việc chưa xác nhận. Worker chết trước ACK thì việc về queue và được giao lại. Đây là at-least-once, không đảm bảo exactly-once: cần khóa idempotency/kết quả bền để chống xử lý trùng. Queue durable và message persistent giữ việc qua broker restart, không thay thế CSDL trạng thái bài nộp.

**3. Nhiều consumer có cùng nhận một bài không?** Cùng queue thì chia việc, mỗi lần giao đến một consumer. BT2 cho ba Grading.Worker chia 10 bài; BT4 cho Notification nghe cùng queue khiến một phần bài chỉ được ghi nhật ký. Cách sửa: Grading xử lý queue công việc rồi phát SubmissionGraded vào fanout exchange; Notification/Audit có queue riêng để mỗi bên nhận một bản sao. Worker gọi API báo điểm dễ thêm nhưng phụ thuộc địa chỉ và thời gian sống API; sự kiện tách các bên tốt hơn.

| Worker | Mã bài chấm trong lượt nộp lại | Số bài |
|---|---|---:|
| W1 | 1006, 1009, 1012 | 3 |
| W2 | 1004, 1007, 1010, 1013 | 4 |
| W3 | 1005, 1008, 1011 | 3 |

Tổng đúng 10 mã khác nhau; phân phối có thể khác ở lần chạy khác. Xem ảnh PT2 và [bt2.json](evidence/bt2.json).

| Tiêu chí | REST nội bộ | gRPC | Hàng đợi |
|---|---|---|---|
| Giao tiếp | Request–response | Request–response/streaming | Qua broker |
| Chờ xử lý | Có | Có | Chờ broker nhận, không chờ chấm |
| Dịch vụ xử lý tắt | Lỗi | Unavailable | Việc chờ nếu broker chạy |
| Mở rộng | Cân bằng tải | Cân bằng tải | Thêm consumer |
| Phụ thuộc | Endpoint/HTTP JSON | Endpoint/proto | Queue/message contract |
| Vận hành | HTTP | HTTP/2, sinh mã | Broker, ACK, retry, lưu bền |

Khi tồn hàng nghìn bài: theo dõi độ trễ và tài nguyên, thêm worker phù hợp, backpressure và chính sách ưu tiên tránh starvation; không bỏ âm thầm bài đã nhận. Retry lỗi tạm cần giới hạn và dead-letter queue trong hệ thống thật.

## Ảnh chạy đúng

Ảnh trong `anh/` là ảnh chụp toàn trang xem **log chạy thật**, kèm lệnh/thao tác, kết quả, đường dẫn có MSSV và kết quả `git rev-parse --short HEAD` là `6e21638` tại thời điểm chạy. HTML cùng tên và log gốc được giữ để kiểm tra. Mỗi PNG ≤ 1 MB, kiểm tra trong [manifest.json](anh/manifest.json). Commit sau ảnh ghi nhận tài liệu/ảnh, không thay đổi mã C# đã chạy.

| Mã | Minh chứng | Ảnh |
|---|---|---|
| CD1 | TaskQueueDemo build 0 lỗi, sender gửi, hai worker ACK/NACK | [![CD1](anh/CD1.png)](anh/CD1.png) |
| CD2 | EduSubmit build 0 lỗi, POST 202, GET Processing, worker in Da cham | [![CD2](anh/CD2.png)](anh/CD2.png) |

## Bảng phá thử có ảnh

Dự đoán trước lượt chạy nằm trong [DU-DOAN.md](DU-DOAN.md). Kết quả dưới đây lấy từ lần chạy nộp lại; bấm ảnh để xem đầy đủ. PT1–PT4 đối chiếu BT1–BT4 cuối bài giảng, kèm các ca lỗi HTTP/broker.

| Thao tác | Dự đoán trước | Kết quả thực tế và giải thích | Ảnh |
|---|---|---|---|
| PT1: POST thiếu answerText, priority 9 | 400, queue không tăng | 400; validation chặn trước publish. Priority 3 trả 202, worker in priority=3 | [![PT1](anh/PT1.png)](anh/PT1.png) |
| JSON `{ abc`, studentId trắng, assignmentId=0, mã không tồn tại | 400/404 | Đúng 400/404; JSON lỗi trước handler, đầu vào sai không được publish | [![HTTP](anh/HTTP.png)](anh/HTTP.png) |
| Tắt worker rồi POST ba bài | 202, Ready=3 | Cả ba được nhận, bật worker chấm tiếp; tách thời gian producer/consumer | [![CD2](anh/CD2.png)](anh/CD2.png) |
| PT2: ba Grading.Worker cùng queue, gửi 10 bài | Chia việc | 10 mã khác nhau, ba worker đều có việc, không broadcast | [![PT2](anh/PT2.png)](anh/PT2.png) |
| PT3a: worker giữ bài 300 giây, chưa ACK | Ready=0, Unacked=1 | Đúng 0/1, log worker có mã bài đang giữ | [![PT3a](anh/PT3a.png)](anh/PT3a.png) |
| PT3b: kill worker rồi bật Replacement | Ready=1, Unacked=0 rồi giao lại | Đúng 1/0 sau kill, cùng mã bài có GIAO LAI và Da cham | [![PT3b](anh/PT3b.png)](anh/PT3b.png) |
| PT4a: Grading + Notification cùng queue, POST 4 bài | Chia nhau | Grading chỉ chấm một phần, không nhận các mã Notification đã lấy | [![PT4a](anh/PT4a.png)](anh/PT4a.png) |
| PT4b: đối chiếu log Notification | Ghi nhật ký phần còn lại | Hai tập mã không giao nhau; cần queue riêng qua fanout cho hai loại nhiệm vụ | [![PT4b](anh/PT4b.png)](anh/PT4b.png) |
| Gửi việc tam-thoi và JSON hong | NACK rồi giao lại / loại thông điệp hỏng | Log có requeue=true, GIAO LAI, ACK và requeue=false | [![CD1](anh/CD1.png)](anh/CD1.png) |
| Tắt riêng broker rồi POST | 503 trong thời hạn chờ | Đạt 503 dưới 8 giây; không báo nhận bài khi publish thất bại | [![HTTP](anh/HTTP.png)](anh/HTTP.png) |
| Bật lại broker có một bài đang chờ | Persistent còn, chấm tiếp | Ready=1 sau restart, worker chấm bài tồn rồi queue rỗng | [![HTTP](anh/HTTP.png)](anh/HTTP.png) |

## Kiểm chứng và nhật ký

Lần nộp lại build cả hai solution: **0 lỗi, 0 cảnh báo**. `verify.py`: **19/19 kiểm tra đạt**; `verify-broker.py`: **4/4 đạt**. Xem [log kiểm thử chính](evidence/resubmit-integration.log), [log broker](evidence/resubmit-broker.log), [kết quả HTTP](evidence/http-results.json).

Ngày 17/12: đọc đề và thông báo nộp lại; tạo nhánh riêng giữ mã nguồn cũ đã merge; khởi động Docker; build tại thư mục MSSV; chạy lại toàn bộ ca chính và broker; chụp bộ CD/PT mới; cập nhật báo cáo, kiểm tra ảnh/commit/phạm vi PR trước khi nộp.

Để chạy lại, đóng API/worker trước, đảm bảo hai queue không có công việc và broker chạy:

```powershell
python verify.py
python verify-broker.py
# Hoặc build + kiểm chứng + chụp ảnh một lượt:
python resubmit-evidence.py
```

Không chạy các script đồng thời; chúng dùng chung queue/cổng. Script từ chối nếu queue còn việc, không tự purge. Script broker chủ động dừng/bật riêng `bai6-rabbitmq` và cố gắng bật lại trong finally. Thử PT3 dùng GRADING_DELAY_SECONDS=300 rồi kill để mô phỏng worker chết trước ACK; giá trị mặc định vẫn 2 giây.

Giới hạn đúng phạm vi Bài 6: worker chấm xong ghi log, chưa phát sự kiện cập nhật API, nên GET vẫn Processing. Store API trong bộ nhớ mất khi restart, chưa có CSDL, outbox hoặc chống trùng bền. Notification.Worker chỉ bật trong BT4.

## Đối chiếu tiêu chí nộp lại

| Tiêu chí | Điểm | Minh chứng |
|---|---:|---|
| Chạy được | 4 | Bốn chương trình chính, build 0 lỗi, CD1/CD2, BT1 trong PT1 |
| Phá thử có ảnh | 2 | Bảng trên nhúng CD/PT/HTTP, PT3a/b và PT4a/b riêng |
| Giải thích | 2 | Ba câu, luồng 5 bước, Ready/Unacked, bảng ba worker, đề xuất fanout |
| requests.http | 1 | 11 ca có đầu vào và kết quả mong đợi, log/ảnh HTTP thực tế |
| Git và PR | 1 | Ít nhất 8 commit mới theo các bước nộp lại, đúng thư mục, .gitignore loại bin/obj; xem GIT-STATUS.md |

Đây là đối chiếu bằng chứng đã kiểm tra, điểm do giảng viên chấm.
