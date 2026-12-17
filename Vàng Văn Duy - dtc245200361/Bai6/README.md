# Bài 6 – Hàng đợi RabbitMQ và Worker Service

Hai ứng dụng .NET 10 minh họa hàng đợi bền vững, consumer ACK thủ công và hệ thống nhận bài chấm bất đồng bộ. RabbitMQ.Client 7.2.2 được dùng trong cả hai solution. Mọi lệnh dưới đây chạy trong PowerShell từ thư mục `Bai6`; bảo đảm Docker đang chạy.

## Docker Compose

Từ thư mục `Bai6`, khởi động RabbitMQ, API và grading worker:

```powershell
docker compose up --build
```

API: `http://localhost:5000`; RabbitMQ Management UI: `http://localhost:15672` (mặc định user `bai6`, password `bai6devpassword`). Có thể đặt `RABBITMQ_USER` và `RABBITMQ_PASSWORD` trong môi trường hoặc file `.env` trước khi chạy Compose. Các giá trị mặc định chỉ dành cho bài thực hành.

Gửi request bằng [requests.http](./AsyncQueueSubmissionSystem/src/Submission.Api/requests.http). Log API và worker xem bằng:

```powershell
docker compose logs -f submission-api grading-worker
```

Để chạy nhiều worker và phân phối giữa ba process:

```powershell
docker compose up --build --scale grading-worker=3
```

Để chạy TaskQueueDemo thay cho grading worker, dùng profile riêng:

```powershell
docker compose --profile taskqueue up --build --scale taskqueue-worker=3 -d rabbitmq taskqueue-worker
docker compose --profile taskqueue run --rm taskqueue-sender
docker compose --profile taskqueue logs -f taskqueue-worker
```

Sender mặc định đưa 10 task vào queue. Để gửi 20 task:

```powershell
docker compose --profile taskqueue run --rm taskqueue-sender TaskQueue.Sender.dll 20
```

Compose dùng tên dịch vụ `rabbitmq` làm host bên trong container, đợi healthcheck broker trước khi khởi chạy ứng dụng, và lưu dữ liệu RabbitMQ trong volume `bai6_rabbitmq_data`.

## Ảnh minh chứng

Các ảnh được chụp từ stack Docker đang chạy. Bài test mẫu được grading worker xử lý với priority 3 và trả điểm 8. Ảnh queue ghi lại lúc job đang xử lý (`Unacked = 1`):

1. [Submission API đang hoạt động](./Images/01-submission-api-health.png)
2. [Kết quả chấm bài và worker xử lý](./Images/02-grading-worker-result.png)
3. [EduSubmit queue: durable, priority và consumer](./Images/03-edu-rabbitmq-queue.png)

## 1. TaskQueueDemo – producer và worker cơ bản

### Build

```powershell
dotnet restore .\TaskQueueDemo\TaskQueueDemo.slnx
dotnet build .\TaskQueueDemo\TaskQueueDemo.slnx
```

### Chạy worker và gửi việc

Mở ba terminal worker và chạy lần lượt (mỗi process nhận tối đa một việc chưa ACK nhờ prefetch = 1):

```powershell
$env:WORKER_NAME = "worker-1"
dotnet run --project .\TaskQueueDemo\src\TaskQueue.Worker
```

Đổi `WORKER_NAME` thành `worker-2` / `worker-3` ở các terminal khác. Sau đó gửi 10 việc:

```powershell
dotnet run --project .\TaskQueueDemo\src\TaskQueue.Sender -- 10
```

**BT2:** ghi lại dòng `Worker <tên> received <MessageId>` của từng worker. Phân phối phụ thuộc tốc độ xử lý và là cạnh tranh giữa các consumer; không đảm bảo chia đều. `MessageId` giúp đối chiếu mỗi task chỉ được broker giao cho một consumer tại một thời điểm.

**BT3 – thử redelivery:** gửi một việc và dừng tiến trình worker ngay sau log `received` nhưng trước `completed`/ACK (xử lý mô phỏng mặc định 2 giây). RabbitMQ sẽ đưa delivery chưa ACK về trạng thái Ready và giao lại khi consumer hoạt động. `Redelivered` trong Management UI hoặc log lần nhận tiếp theo thể hiện việc giao lại. Việc dừng sau ACK không làm message được giao lại.

## 2. AsyncQueueSubmissionSystem – EduSubmit

### Build và chạy

```powershell
dotnet restore .\AsyncQueueSubmissionSystem\AsyncQueueSubmissionSystem.slnx
dotnet build .\AsyncQueueSubmissionSystem\AsyncQueueSubmissionSystem.slnx
```

Chạy API trên terminal thứ nhất:

```powershell
dotnet run --project .\AsyncQueueSubmissionSystem\src\Submission.Api --launch-profile http
```

Chạy một hoặc nhiều worker khác nhau trên terminal khác:

```powershell
$env:WORKER_NAME = "grader-1"
dotnet run --project .\AsyncQueueSubmissionSystem\src\Grading.Worker
```

Gửi các request trong [requests.http](./AsyncQueueSubmissionSystem/src/Submission.Api/requests.http) bằng VS Code REST Client. `POST /api/submissions` trả **HTTP 202 Accepted** cùng `submissionId` và `statusUrl` vì API chỉ xác nhận đã xếp bài vào queue; worker chấm sau, client kiểm tra kết quả qua `GET /api/submissions/{id}`. Trình tự: (1) client gửi bài, (2) API kiểm tra dữ liệu, (3) API publish job persistent và trả 202, (4) worker nhận và chấm, (5) worker publish kết quả rồi ACK job; API cập nhật trạng thái từ queue kết quả.

BT1 được thực hiện trong cả request và job: `priority` chỉ nhận 1–3, sai giá trị trả 400; API đặt priority lên RabbitMQ message và worker ghi priority cùng mã bài vào log. Queue hỗ trợ tối đa ba mức; số lớn hơn là ưu tiên cao hơn.

**Trạng thái RabbitMQ:** `Ready` là job đang chờ; `Unacked` là job đã giao cho consumer nhưng chưa được ACK. Worker chỉ ACK sau khi publish kết quả thành công. Nếu worker chết trước ACK, broker redeliver job (xử lý at-least-once). Consumer cần cân nhắc tính idempotent vì redelivery có thể làm chạy lại tác vụ.

**BT2:** chạy ba worker với `WORKER_NAME=grader-1`, `grader-2`, `grader-3`, gửi 10 request. Ghi lại worker tương ứng trong log `completed <SubmissionId>`; `Grader` trong kết quả status cho phép đối chiếu. Cạnh tranh không chia đều hoặc đảm bảo worker cụ thể.

**BT4:** nhiều consumer cùng queue chia sẻ message — mỗi message được giao cho một consumer, không phát đồng thời cho tất cả. Để broadcast một event cho mọi consumer, publish qua exchange kiểu `fanout` và bind **một queue riêng cho mỗi consumer/service**. Không bind chung một queue nếu mọi bên đều phải nhận bản sao.

API hiện giữ status trong bộ nhớ của process; restart API sẽ làm mất các status cũ. Job queue và message được cấu hình durable/persistent; production cần lưu status bền vững (ví dụ database) và xử lý idempotency.

## “Phá thử”

| Thử nghiệm | Kết quả mong đợi | Quan sát | Cách khắc phục |
|---|---|---|---|
| Dừng RabbitMQ, gửi bài hợp lệ | API trả 503, không giả vờ nhận bài | Log `Could not enqueue submission` | Khởi động broker rồi thử lại |
| Gửi priority 0 hoặc 4 | HTTP 400 | Thông báo priority phải từ 1 đến 3 | Chọn mức 1, 2 hoặc 3 |
| Bỏ `answerText` | HTTP 400 | `answerText is required` | Gửi nội dung câu trả lời |
| Dừng worker trước ACK | Message về Ready và được giao lại | Redelivered / log nhận cùng submission lần nữa | Khởi động worker; đảm bảo xử lý idempotent |
| Gửi JSON lỗi cú pháp | HTTP 400 | Body request không hợp lệ | Sửa JSON trước khi gửi |

## Dọn container và build output

```powershell
docker compose down
```

Để xóa cả volume lưu dữ liệu queue:

```powershell
docker compose down --volumes
```

Không đưa thư mục `bin/` và `obj/` vào bài nộp; sau khi kiểm thử có thể xóa các thư mục build đó trong `TaskQueueDemo` và `AsyncQueueSubmissionSystem`.
