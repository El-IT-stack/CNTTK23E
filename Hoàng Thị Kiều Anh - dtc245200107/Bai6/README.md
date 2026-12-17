# Bài 6 · Hàng đợi RabbitMQ và Worker Service

Tài liệu thực hành: `C:\Users\Admin\Downloads\Bai6_Hang-doi-RabbitMQ-Worker_Bai-giang.pdf`.
Các ví dụ được đặt riêng trong `bai6`, không chỉnh các bài trước. Thư mục gồm hai solution độc lập theo Phần 2 (PI 6.2, tiết 2–3) và Phần 3 (PI 6.3, tiết 4–5).

## Yêu cầu

- .NET SDK 10 (project theo EduSubmit sẵn có trong workspace).
- Docker Desktop đang chạy.
- RabbitMQ.Client 7.2.2 được khai báo trong từng project; lần restore đầu cần truy cập NuGet.

## Ảnh minh chứng

Các ảnh hiện có trong `image`:

- `01-rabbitmq.png`: giao diện RabbitMQ Management.
- `02-taskqueue-ready5.png`: queue `demo.task.queue` có Ready = 5, Unacked = 0.
- `03-taskqueue-worker-ack.png`: worker nhận và ack task.
- `04-edusubmit-api-202.png`: API trả 202 và submissionId.
- `05-grading-worker-listening.png`: Grading.Worker đang lắng nghe queue.
- `06-edusubmit-worker-graded.png`: worker chấm bài và in điểm.
- `07-edusubmit-queue-ready3.png`: queue grading có Ready = 3, Unacked = 0.

Các ảnh còn lại nên chụp từ lần chạy thực tế theo checklist dưới đây. Lưu trực tiếp vào `bai6/image` với đúng tên đã cho. Trong ảnh phải thấy tên queue/endpoint, trạng thái hoặc kết quả; tránh cắt mất thanh địa chỉ hay dòng lệnh quan trọng.

| Tên ảnh | Bước/minh chứng | Phần cần lọt vào ảnh |
|---|---|---|
| `03-taskqueue-worker-ack.png` | Phần 2: worker nhận và ack | Terminal có các dòng `Nhan TASK-...`, `Xong TASK-... -> ack`; RabbitMQ Queues có Ready = 0, Unacked = 0. Chụp hai cửa sổ cạnh nhau nếu vừa đọc được. |
| `04-edusubmit-api-202.png` | Phần 3: API nhận bài | REST Client hiển thị POST `/api/submissions`, phản hồi `202 Accepted`, `submissionId`, `statusUrl`; che thông tin cá nhân nếu có. |
| `06-edusubmit-worker-graded.png` | Phần 3: worker chấm nền | Terminal `Grading.Worker` có `Da cham submission ... score=...`; nếu được, để kèm cửa sổ API/REST Client thể hiện request đã trả 202. |
| `08-redelivery-unacked-before-stop.png` | BT3: worker đang cầm message | Khi worker đang delay chấm, RabbitMQ queue `edusubmit.grading.jobs` hiển thị Ready = 0, Unacked = 1. Chụp trước khi dừng worker. |
| `09-redelivery-ready-after-stop.png` | BT3: message được trả lại | Sau khi dừng worker chưa ack, cùng queue hiển thị Ready = 1, Unacked = 0. |
| `10-redelivery-worker-received.png` | BT3: worker nhận lại (nên có) | Worker bật lại và log `GIAO LAI` / `Redelivered` cùng submission ID tương ứng. |
| `11-edusubmit-priority-validation.png` | BT1 Priority | REST Client hiển thị request priority = 9 và response 400; nên chụp thêm ca priority = 3 được 202 hoặc log worker in `priority=3`. |

Lưu ý: `Ready` và `Unacked` là số liệu thay đổi theo lúc chụp. Không tạo ảnh giả cho các ca này; chụp từ ứng dụng và RabbitMQ đang chạy thực tế.

## Khởi động RabbitMQ

Mở PowerShell cửa sổ 1 và để lệnh chạy:

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Trang quản trị: http://localhost:15672, tài khoản `guest` / `guest`. Trong **Queues**, `Ready` là số việc chờ, `Unacked` là việc worker đã nhận nhưng chưa xác nhận.

## Phần 2 · PI 6.2 · Tiết 2–3: TaskQueueDemo

`TaskQueueDemo/src` có ba project như slide 30: `Messaging.Contracts`, `MessageSender`, `TaskProcessor`. Queue `demo.task.queue` được cả sender và worker khai báo cùng tham số bền vững; sender gửi JSON UTF-8 với `ContentType`, `MessageId`, `Persistent`. Worker dùng `BackgroundService`, `AsyncEventingBasicConsumer`, `autoAck:false`, prefetch mặc định 1. Xử lý xong mới ack; lỗi tạm nack/requeue; JSON không hợp lệ nack bỏ.

Từ thư mục `bai6`:

```powershell
dotnet build .\TaskQueueDemo\TaskQueueDemo.slnx
```

Mở cửa sổ 2, vào `bai6` rồi gửi 5 việc khi chưa bật worker:

```powershell
dotnet run --project .\TaskQueueDemo\src\MessageSender -- 5
```

Trang quản trị sẽ có `demo.task.queue` với Ready = 5, Unacked = 0. Sau đó mở cửa sổ 3 để chạy worker:

```powershell
dotnet run --project .\TaskQueueDemo\src\TaskProcessor
```

Gửi mức ưu tiên 3 (worker xử lý giả lập trong 1 giây thay vì 2):

```powershell
dotnet run --project .\TaskQueueDemo\src\MessageSender -- 3 "gap" 3
```

Chạy worker thứ hai trong cửa sổ khác để thấy competing consumers:

```powershell
dotnet run --project .\TaskQueueDemo\src\TaskProcessor -- --Worker:Name=W2
```

Cấu hình có thể đặt ở `TaskProcessor/src/appsettings.json`, biến môi trường `RabbitMQ__HostName`, hoặc đối số dòng lệnh `--Worker:Name=W2`. `DelaySeconds` và `PrefetchCount` cũng đọc từ cấu hình.

## Phần 3 · PI 6.3 · Tiết 4–5: EduSubmit chấm bài nền

`AsyncQueueSubmissionSystem/src` gồm `EduSubmit.Contracts`, `Submission.Api` và `Grading.Worker`. API kiểm tra đầu vào, cấp mã, publish JSON persistent tới `edusubmit.grading.jobs`, rồi trả `202 Accepted` cùng `submissionId`/`statusUrl`. API không gọi hàm chấm. Worker nhận, chấm theo tốc độ riêng, in điểm và chỉ ack sau khi xong. Bài thực hành giữ trạng thái trong bộ nhớ và không gửi điểm ngược về API, đúng phạm vi một chiều của PDF; do đó GET có thể vẫn trả `Processing` sau khi worker chấm xong.

Build solution:

```powershell
dotnet build .\AsyncQueueSubmissionSystem\AsyncQueueSubmissionSystem.slnx
```

Mở cửa sổ 2 chạy API (cổng 5000):

```powershell
dotnet run --project .\AsyncQueueSubmissionSystem\src\Submission.Api
```

Mở REST Client với `AsyncQueueSubmissionSystem/requests.http` và chạy GET health check, POST hợp lệ, GET trạng thái, GET 404, priority 9, thiếu `answerText`, và JSON lỗi. POST hợp lệ cần trả 202; priority sai, thiếu trường, hoặc JSON sai phải trả 400. Chỉ JSON hợp lệ được xếp hàng.

Mở cửa sổ 3 để chạy consumer:

```powershell
dotnet run --project .\AsyncQueueSubmissionSystem\src\Grading.Worker
```

### Lệnh chụp các ảnh Bài 6 còn thiếu

Chạy các lệnh sau trong PowerShell từ thư mục `D:\PTUDPT\Code_demo\bai6`. Các lệnh khởi động ứng dụng; dùng `Win + Shift + S` để tự chụp vùng màn hình rồi lưu vào `image` với tên chỉ định. Hai ảnh đầu đã có.

**Ảnh 03 — TaskQueue worker ack:** gửi 5 việc rồi bật worker:

```powershell
dotnet run --project .\TaskQueueDemo\src\MessageSender -- 5
dotnet run --project .\TaskQueueDemo\src\TaskProcessor
```

Chụp terminal có các dòng `Nhan TASK` và `Xong ... -> ack`; nếu vừa đọc được, đặt cạnh trang RabbitMQ có queue `demo.task.queue`, Ready = 0, Unacked = 0. Lưu `image\03-taskqueue-worker-ack.png`.

**Ảnh 04–07 đã có**: API trả 202, Grading.Worker đang lắng nghe, worker chấm xong, và queue giữ ba việc khi worker dừng.

**Ảnh 08 — Unacked trước khi dừng worker:** để API chạy, sau đó ở terminal worker:

```powershell
$env:GRADING_DELAY_SECONDS="10"
$env:WORKER_NAME="W1"
dotnet run --project .\AsyncQueueSubmissionSystem\src\Grading.Worker
```

Gửi một POST hợp lệ từ `requests.http`. Trong lúc worker đang chờ 10 giây, RabbitMQ > Queues and Streams > `edusubmit.grading.jobs`: chụp tên queue với Ready = 0, Unacked = 1 **trước khi dừng worker**. Lưu `image\08-redelivery-unacked-before-stop.png`, rồi nhấn Ctrl+C ở cửa sổ worker.

**Ảnh 09 — Message được trả lại:** refresh trang queue sau khi worker dừng. Chụp Ready = 1, Unacked = 0. Lưu `image\09-redelivery-ready-after-stop.png`.

**Ảnh 10 — Worker nhận lại message:** bật worker lại:

```powershell
$env:GRADING_DELAY_SECONDS="2"
$env:WORKER_NAME="W2"
dotnet run --project .\AsyncQueueSubmissionSystem\src\Grading.Worker
```

Chụp terminal có cùng submission ID và dấu `GIAO LAI` (Redelivered). Lưu `image\10-redelivery-worker-received.png`.

**Ảnh 11 — Priority:** gửi ca `priority: 9` trong `requests.http`; chụp request và phản hồi 400. Gửi tiếp ca `priority: 3`; chụp phản hồi 202 hoặc log worker in `priority=3`. Lưu `image\11-edusubmit-priority-validation.png` (nếu cần hai ảnh riêng, dùng `11a-priority-invalid-400.png` và `11b-priority-valid-202.png`).

Nộp bài và quan sát log `Da cham submission ... score=...`; queue giảm tới Ready = 0, Unacked = 0. Tắt worker, nộp ba bài: API vẫn trả 202 và Ready tăng 3. Bật worker lại để xử lý backlog. Gửi 10 bài với ba worker để quan sát competing consumers; phân bổ phụ thuộc lịch chạy, tổng số bài phải là 10 và không worker nào nhận cùng một delivery đồng thời.

Để giả lập worker xử lý lâu khi thử giao lại, đặt biến môi trường trong cửa sổ worker trước khi chạy, ví dụ `$env:GRADING_DELAY_SECONDS="10"`; dừng worker giữa lúc Unacked = 1 để broker trả delivery chưa ack về Ready. Mỗi tiến trình dùng biến `$env:WORKER_NAME="W1"` (đổi W2/W3 cho các cửa sổ khác). RabbitMQ phải bật trước khi API publish; broker tắt khiến publish lỗi và API không thể trả 202 thành công.

## Luồng 5 bước

```text
Client --POST--> Submission.Api --JSON persistent--> RabbitMQ queue
Client <--202 + submissionId/statusUrl-- Submission.Api
RabbitMQ --deliver--> Grading.Worker --chấm xong, BasicAck--> RabbitMQ xóa message
Client --GET statusUrl--> Submission.Api (trạng thái demo trong bộ nhớ)
```

Thời gian chấm không biến mất: HTTP chỉ đợi API nhận và publish; worker chấm sau đó. Hàng đợi giúp hấp thụ backlog khi worker chậm hoặc tạm dừng, còn RabbitMQ vẫn là dịch vụ cần hoạt động để nhận việc.

## Phá thử / dự đoán và quan sát

| Thao tác | Dự đoán | Kết quả cần quan sát | Giải thích |
|---|---|---|---|
| Dừng worker, POST ba bài hợp lệ | API vẫn trả 202; Ready tăng 3 | Ready = 3, Unacked = 0; bật worker thì xử lý hết | Producer và consumer tách thời gian; queue bền giữ việc |
| POST thiếu `answerText` | 400; không tạo delivery | Không có message mới trong queue | API kiểm tra request trước khi publish |
| Gửi priority 9 | 400; không xếp việc | Worker không nhận bài này | BT1: miền priority được kiểm tra là 1..3 |
| Dừng worker giữa lúc đang chấm, trước ack | Delivery được giao lại | Unacked trở về 0, Ready tăng; log worker sau có thể hiện GIAO LAI | `autoAck:false`; broker giữ message tới ack |
| Tắt RabbitMQ rồi POST | Publish thất bại, API 500 | BrokerUnreachableException trong log API | Không thể xác nhận tiếp nhận nếu broker không nhận message |
| Khai báo cùng queue với `durable:false` | Lỗi 406 PRECONDITION_FAILED | RabbitMQ từ chối channel do tham số không tương đương | Tất cả bên khai báo cùng queue phải dùng cùng thuộc tính |

### BT1

`Priority` là trường cuối có mặc định 1 trong request và job message. API chỉ chấp nhận 1–3; worker in priority khi nhận. Trong TaskQueueDemo, priority 3 xử lý giả lập một giây. Priority trong EduSubmit là metadata theo yêu cầu BT1, chưa cấu hình RabbitMQ queue ưu tiên.

### BT2

Để ghi bảng phân bổ thật, dừng worker cũ, đặt `WORKER_NAME` khác nhau rồi chạy ba cửa sổ worker và gửi 10 việc. Điền số liệu quan sát được:

| Worker | Submission ID đã chấm | Số bài |
|---|---|---:|
| W1 | Ghi từ log chạy thực tế |  |
| W2 | Ghi từ log chạy thực tế |  |
| W3 | Ghi từ log chạy thực tế |  |
| **Tổng** | **Không trùng ID** | **10** |

Chưa có số liệu chạy thực tế được ghi sẵn; mỗi lần phân chia có thể khác nhau.

### BT4

Hai consumer trên cùng một queue chia nhau message (competing consumers); mỗi message chỉ được giao cho một consumer tại một thời điểm, không phải cả hai. Nếu grading và notification đều cần mọi message, dùng exchange fanout và một queue riêng cho mỗi consumer (phần pub/sub của Bài 7).

## Ghi chú tính đúng phạm vi

- Hai solution và mọi file Bài 6 chỉ nằm trong thư mục `bai6`; không thêm project vào EduSubmit cũ.
- In-memory status store minh họa nội dung slide 50; restart API sẽ mất trạng thái và bài này chưa thêm callback từ worker.
- Publisher mở connection theo mỗi publish như mã slide 51; slide có nêu singleton connection như tối ưu mở rộng, không phải mục tiêu bước thực hành chính.
- Không tạo commit, PR, hoặc push.
