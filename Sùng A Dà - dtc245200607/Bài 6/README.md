# Bài 6 – Hàng đợi RabbitMQ và Worker Service

Solution này triển khai các bước thực hành trong bài giảng: TaskQueueDemo (producer/worker), EduSubmit (API trả `202`, worker chấm nền), BT1–BT4, tệp `requests.http` và bảng phá thử.

## Kiến trúc

```mermaid
flowchart LR
  Client -->|POST /api/submissions| API[Submission.Api :5000]
  API -->|JSON, persistent| Q[(RabbitMQ edusubmit.grading.jobs)]
  Q -->|manual ack| W1[Grading.Worker W1]
  Q -->|manual ack| W2[Grading.Worker W2]
  API -->|GET statusUrl| Client
```

API cấp mã submission, publish job rồi trả `202 Processing`. Worker chấm sau hai giây, in điểm ra log và ACK. Theo phạm vi bài giảng, worker chưa gọi ngược API cập nhật điểm; GET status tiếp tục trả `Processing`. Store trạng thái nằm trong RAM nên mất khi API khởi động lại.

## Cần cài

- .NET 10 SDK
- Docker Desktop đang chạy, hoặc RabbitMQ tại `localhost:5672`
- Gói `RabbitMQ.Client` 7.2.2 (NuGet)

## Chạy EduSubmit từng bước

Mở PowerShell tại thư mục Bài 6.

1. Khởi động RabbitMQ và Management UI:

   ```powershell
   docker compose up -d rabbitmq
   ```

   Mở http://localhost:15672 với tài khoản `guest` / `guest`. Queue được tạo khi API hoặc worker kết nối.

2. Restore và build:

   ```powershell
   dotnet restore Bai6.slnx
   dotnet build Bai6.slnx
   ```

3. Chạy API trong terminal thứ nhất:

   ```powershell
   dotnet run --project src/Submission.Api
   ```

4. Khi chưa có grading worker, gửi bốn POST hợp lệ ở `requests.http`. Mỗi POST trả `202`; queue `edusubmit.grading.jobs` sẽ có `Ready=4`, `Unacked=0`.

5. Chạy worker trong terminal thứ hai:

   ```powershell
   $env:WORKER_NAME="W1"; dotnet run --project src/Grading.Worker
   ```

   Log có dòng `Da cham submission ...`; sau khi xử lý xong, Management UI có `Ready=0`, `Unacked=0`.

6. BT1: request priority 3 được nhận và in trong log; priority 9 hoặc answer rỗng trả 400. Nếu bỏ `priority`, giá trị mặc định là 1.

7. BT2: mở thêm hai terminal; đặt `WORKER_NAME` lần lượt là `W2` và `W3`, rồi chạy cùng lệnh worker. Gửi mười POST và ghi lại worker thực tế xử lý từng mã. Ba consumer cùng nghe một queue, mỗi job chỉ được giao cho một worker.

8. BT3: đặt `GRADING_DELAY_SECONDS=10`, gửi một job, chờ log `Nhan #...`, rồi dừng worker bằng Ctrl+C khi đang chấm. Job chưa ACK sẽ được broker đưa về Ready. Bật worker lại và kiểm tra log `GIAO LAI`.

9. BT4: dừng các consumer, chạy `Notification.Worker` và `Grading.Worker` đồng thời trên cùng queue, rồi gửi bốn job. Hai worker chia nhau job; notification worker ACK job nó nhận nên một số bài không được chấm. Cách sửa: Grading.Worker phát `SubmissionGraded` vào fanout exchange; mỗi subscriber có queue riêng, ví dụ `edusubmit.notifications` và `edusubmit.audit`.

## TaskQueueDemo (phần 6.2)

Chạy `TaskProcessor` và `MessageSender` trong hai terminal:

```powershell
$env:WORKER_NAME="W1"; dotnet run --project src/TaskProcessor
# terminal khác
 dotnet run --project src/MessageSender -- 5 "Cham bai" 3
```

`TaskProcessor` khai báo queue durable, đặt prefetch=1, consume với `autoAck=false`, và chỉ ACK sau khi xử lý. Priority 3 giả lập xử lý một giây; mức khác dùng `Worker:DelaySeconds`. JSON lỗi bị NACK với `requeue=false`; lỗi tạm được NACK với `requeue=true`. `MessageSender` mặc định gửi năm việc vào `demo.task.queue` rồi thoát ngay.

## BT2 – ghi lại phân công thực tế

Gửi mười bài khi W1/W2/W3 đang chạy, đợi log hoàn tất rồi điền mã submission thực tế:

| Worker | Submission IDs thực tế | Số bài |
|---|---|---:|
| W1 | điền từ log | |
| W2 | điền từ log | |
| W3 | điền từ log | |
| Tổng | không trùng lặp | 10 |

## BT3 – minh chứng giao lại

Trong Management UI, chụp queue trước khi dừng worker (`Ready=0`, `Unacked=1`) và sau khi kết nối worker đóng (`Ready=1`, `Unacked=0`). Khi bật worker lại, log cần cho thấy job được giao lại. Chưa có ảnh hoặc số liệu giả lập trong repository.

## BT4 – kết quả và đề xuất

Một queue với nhiều consumer là competing consumers: mỗi message chỉ tới một consumer. `Notification.Worker` có thể lấy mất job của `Grading.Worker`. Nếu cả grading và notification cần nhận sự kiện, Grading.Worker publish `SubmissionGraded` vào fanout exchange, rồi tạo queue riêng cho từng subscriber và bind từng queue vào exchange đó.

## Ảnh minh chứng cần nộp

Lưu ảnh trong thư mục [`anh/`](anh/README.md), định dạng PNG/JPG và mỗi ảnh không quá 1 MB. Ảnh phải chụp thao tác cùng kết quả; phần terminal hoặc cửa sổ làm việc cần nhìn thấy MSSV và mã commit ngắn (`git rev-parse --short HEAD`). Không dùng ảnh minh họa thay cho kết quả chạy thật.

| Mã ảnh | Nội dung cần chụp | Tệp | Trạng thái |
|---|---|---|---|
| CD1 | Chạy TaskQueueDemo và kết quả xử lý | `anh/CD1.png` | Có ảnh; MSSV, đường dẫn và commit hiển thị |
| CD2 | REST Client gửi request và phản hồi HTTP | `anh/CD2.png` | Cần chụp lại; ảnh hiện tại không cho thấy request/response đầy đủ |
| PT1 | Priority hợp lệ và không hợp lệ | `anh/PT1.png` | Có ảnh; MSSV, đường dẫn và commit hiển thị |
| PT2 | Ba worker phân công 10 submission, thấy mã bài và worker trong log | `anh/PT2.png` | Cần chụp lại; ảnh hiện có chưa chứng minh đủ ba worker và 10 bài |
| PT3 | Dừng worker khi đang xử lý và quan sát message được đưa lại vào queue | `anh/PT3.png` | Cần chụp lại; ảnh hiện tại chỉ cho thấy worker xử lý bình thường |
| PT3a | Trước khi dừng worker: Ready=0, Unacked=1 | `anh/PT3a.png` | Chưa có ảnh |
| PT3b | Sau khi worker mất kết nối: Ready=1, Unacked=0 và log giao lại | `anh/PT3b.png` | Chưa có ảnh |
| PT4a | Hai consumer cùng queue, Notification.Worker nhận một số job | `anh/PT4a.png` | Có ảnh; đường dẫn MSSV và commit hiển thị |
| PT4b | Giải thích cách sửa BT4 bằng exchange và queue riêng cho subscriber | `anh/PT4b.png` | Có ảnh; cần đảm bảo nội dung giải thích đọc rõ |

Các ảnh được đánh dấu cần chụp lại/chưa có cần chụp trên máy chạy RabbitMQ, đồng thời hiển thị đường dẫn thư mục MSSV và mã commit ngắn trong cùng khung hình.

## REST requests

Mở `requests.http` bằng REST Client trong VS Code. Tệp có health GET, POST hợp lệ, priority 3/9, status, 404, answer rỗng, JSON lỗi và ca RabbitMQ tắt. Khi broker không truy cập được, POST hợp lệ trả 500 với thông báo an toàn; submission chưa publish được sẽ bị xóa khỏi store RAM.

## Kết quả đã kiểm tra trong workspace

- `dotnet restore Bai6.slnx` thành công.
- `dotnet build Bai6.slnx --no-restore`: 0 lỗi, 0 cảnh báo.
- Khi API chạy riêng: health trả 200; status ID lạ trả 404; answer rỗng, priority 9 và JSON sai trả 400.
- RabbitMQ chưa chạy được trong môi trường này, vì Docker daemon không kết nối được. Do đó các ca 202/ACK, Ready/Unacked, BT2–BT4 còn cần chạy trên máy có RabbitMQ để ghi kết quả thật.

## Bảng phá thử

| Thao tác | Dự đoán | Kết quả quan sát | Giải thích |
|---|---|---|---|
| POST thiếu hoặc rỗng `answerText` | 400, không vào queue | Đã kiểm tra: 400 | API validate trước khi publish |
| POST JSON hỏng `{ abc` | 400, không vào queue | Đã kiểm tra: 400 | Body không parse được thành request |
| POST priority 9 | 400, không vào queue | Đã kiểm tra: 400 | BT1 chỉ nhận priority 1–3 |
| Tắt worker, POST bài hợp lệ | 202; Ready tăng 1 | Chưa chạy: broker chưa bật | Queue durable giữ job chờ worker |
| Tắt RabbitMQ, POST bài hợp lệ | 500; publish thất bại | Đã kiểm tra: 500 | API không thể gửi khi broker không sẵn sàng |

## Tiêu chí nộp và Git

- Build không lỗi; TaskQueueDemo gửi/nhận; POST trả 202; worker in điểm; BT1 trả 400 cho priority sai.
- `requests.http` có ít nhất sáu ca, gồm status, 404, answer rỗng, JSON hỏng và ghi chú RabbitMQ tắt.
- README giải thích luồng năm bước, Ready/Unacked, kết quả BT2, BT4 và bảng phá thử.
- Không đưa `bin/`, `obj/` vào Git. Bài giảng yêu cầu tối thiểu tám commit theo từng bước và một PR. Tiêu đề mẫu: `Bai6 - dtc245200607 - Sùng A Dà`.
