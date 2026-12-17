# Bài 6 — RabbitMQ Work Queue và Worker Service

Bài làm gồm hai ứng dụng .NET 10 độc lập:

- `TaskQueueDemo`: console sender đưa công việc vào durable queue; Worker Service nhận và xử lý.
- `AsyncQueueSubmissionSystem`: REST API nhận bài, RabbitMQ xếp hàng chấm bất đồng bộ, Grading Worker chấm bài và gửi kết quả về API qua queue kết quả.

## Yêu cầu và RabbitMQ

Cần .NET 10 SDK và RabbitMQ chạy tại `localhost:5672`. Có thể chạy RabbitMQ cục bộ bằng Docker:

```powershell
docker run -d --name bai6-rabbitmq -p 5672:5672 -p 15672:15672 rabbitmq:4-management
```

Tài khoản mặc định trong các cấu hình ví dụ là `guest/guest` và chỉ phù hợp với RabbitMQ cục bộ. Đổi URI bằng biến môi trường `RabbitMq__Uri` trước khi chạy nếu broker dùng địa chỉ hoặc thông tin đăng nhập khác. Management UI (nếu bật) nằm tại `http://localhost:15672`.

## 1. TaskQueueDemo

Mở hai terminal trong thư mục `Bai6` (thư mục chứa `Bai6.slnx`).

Terminal 1 — nhận và xử lý các công việc:

```powershell
dotnet run --project .\TaskQueueDemo\src\TaskQueueDemo.Worker
```

Terminal 2 — gửi một công việc (phần đối số sau `--` là nội dung):

```powershell
dotnet run --project .\TaskQueueDemo\src\TaskQueueDemo.Sender -- "Resize image..."
```

Queue `task_queue` và message đều được cấu hình bền vững; sender bật publisher confirms, worker dùng prefetch 1 và manual ACK sau khi xử lý. Lỗi giải mã/xử lý sẽ NACK message không requeue và chuyển nó vào `task_queue.dead`, tránh vòng lặp poison message. Client tự phục hồi kết nối; worker thử kết nối lại nếu broker chưa sẵn sàng.

## 2. EduSubmit asynchronous grading

Terminal 1 — chạy Grading Worker:

```powershell
dotnet run --project .\AsyncQueueSubmissionSystem\src\Grading.Worker
```

Terminal 2 — chạy REST API:

```powershell
dotnet run --project .\AsyncQueueSubmissionSystem\src\Submission.Api --urls http://localhost:5000
```

Gửi request mẫu bằng `.\AsyncQueueSubmissionSystem\requests.http` hoặc:

```powershell
$body = '{"assignmentId":1,"studentId":"SV001","answerText":"RabbitMQ cho phép worker chấm bài bất đồng bộ.","priority":2}'
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body $body
```

`POST /api/submissions` kiểm tra dữ liệu và `priority` từ 1 đến 3 trước khi publish. Khi publish thành công, API trả HTTP 202 và URL trạng thái. Grading worker nhận từ `edusubmit.grading.jobs`, log mức ưu tiên, chấm bài rồi publish kết quả vào `edusubmit.grading.results`; API nhận kết quả và cập nhật trạng thái.

Queue grading bật priority tối đa 3. RabbitMQ ưu tiên message có mức cao hơn trong các message đang chờ; message đã giao cho worker không bị thu hồi. Queue và message là durable/persistent, publisher confirms được bật cho job và kết quả. Worker dùng manual ACK và prefetch 1; lỗi xử lý bị NACK và chuyển tới `edusubmit.grading.jobs.dead`. Kết quả được publish xác nhận trước khi job được ACK; kết quả không xử lý được chuyển tới `edusubmit.grading.results.dead`.

Endpoint `GET /api/submissions/{submissionId}` trả trạng thái `Queued` hoặc `Graded`; ID không tồn tại trả 404. Ví dụ chạy ở Development cũng cung cấp OpenAPI tại `/openapi/v1.json`.

### Giới hạn của bản demo

Trạng thái submission được giữ trong bộ nhớ của tiến trình API nên bị mất khi API khởi động lại; hệ thống production cần cơ sở dữ liệu bền vững, idempotency và cách phối hợp trạng thái phù hợp khi scale nhiều API instance. Các message lỗi được giữ ở dead-letter queue để kiểm tra/thử xử lý lại thủ công, không có retry vô hạn tự động. Publisher confirms giúp xác nhận broker đã nhận publish nhưng không tạo bảo đảm giao dịch end-to-end giữa broker và trạng thái API.

### Thử nghiệm lỗi và khôi phục

- Tắt TaskQueue worker, gửi một task rồi khởi động worker: message vẫn nằm trong durable queue và được xử lý sau đó.
- Gửi task có nhiều dấu chấm, dừng worker giữa lúc đang xử lý rồi khởi động lại: message chưa ACK được RabbitMQ giao lại. Đây là giao nhận at-least-once; xử lý thực tế cần idempotent để chịu được message trùng.
- Tắt RabbitMQ rồi gửi một bài EduSubmit hợp lệ: API trả HTTP 503 thay vì xác nhận đã xếp hàng. Khi broker chạy lại, worker và consumer kết nối lại.
- Gửi priority `0` hoặc `4`: API trả HTTP 400 trước khi tạo message. Priority hợp lệ `1`, `2`, `3` được log ở Grading Worker; khi có backlog, mức cao hơn được ưu tiên.
- Message hỏng hoặc lỗi xử lý bị đưa vào queue `.dead`; có thể xem queue và số message trong RabbitMQ Management UI.

## Build và kiểm thử

```powershell
dotnet build .\Bai6.slnx
```

Khi RabbitMQ đang chạy, chạy hai ví dụ riêng và thử các request hợp lệ, priority ngoài khoảng 1–3, trạng thái đang chờ/đã chấm và submission không tồn tại. Không cần thêm thư mục `bin/` hoặc `obj/` vào Git; các thư mục này đã được ignore.

## Ảnh minh chứng

Các ảnh được chụp sau khi chạy cả hai worker, Submission API và RabbitMQ thật trong Docker. Kết quả bao gồm POST nhận HTTP 202, trạng thái chấm hoàn tất, kiểm tra priority lỗi, ACK của durable queue và OpenAPI:

![Kiểm thử end-to-end Bài 6 với RabbitMQ và Worker Service](screenshots/bai6-e2e-report.png)

![OpenAPI của Submission API đang chạy](screenshots/edusubmit-openapi.png)

### Ảnh minh chứng chạy lại

- [Terminal Worker/API, HTTP 202 và trạng thái Graded](screenshots/terminal-api-worker-proof.png)
- [RabbitMQ queues và cấu hình durable/priority](screenshots/rabbitmq-queues.png)
- [OpenAPI đang chạy](screenshots/openapi.png)
- [GET trạng thái Graded](screenshots/graded-status.png)
- [Các request kiểm thử](screenshots/requests-http.png)
