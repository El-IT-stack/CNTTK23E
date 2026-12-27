# Bài 6 — RabbitMQ và Worker Service

## Tóm tắt kiến thức (3 câu)

`Submission.Api` kiểm tra dữ liệu, gửi `GradingJobMessage` dạng JSON vào queue durable rồi trả `202 Accepted` cùng `submissionId` và `statusUrl`. `Grading.Worker` nhận message với manual acknowledgement, chỉ `ack` sau khi chấm xong; lỗi tạm thời được `nack` để đưa lại queue và lỗi dữ liệu không hợp lệ bị loại để tránh lặp vô hạn. Nhờ vậy HTTP chỉ xác nhận đã xếp việc, còn thời gian chấm chuyển sang tiến trình nền và số worker có thể tăng độc lập với API.

## Bằng chứng chạy và phá thử

Lưu ảnh PNG/JPG trực tiếp trong `anh/`; mỗi ảnh cần thấy thao tác, kết quả, đường dẫn `Trần Tuấn Anh - dtc245200615/Bai6` và mã ngắn lấy bằng `git rev-parse --short HEAD`. Giữ mỗi ảnh dưới 1 MB. Các mục được chấm theo ảnh nên cần chụp sau khi chạy đúng lệnh và bổ sung ảnh thật trước khi nộp.

| Mã ảnh | Thao tác / ca phá thử | Kết quả cần thấy | Ảnh |
|---|---|---|---|
| CD1 | Gửi 5 JSON vào `demo.task.queue`, chưa bật worker | Queue có 5 message ready | `anh/CD1.png` |
| CD2 | Chạy hai `TaskProcessor` | Worker xử lý; queue còn 0 ready và 0 unacknowledged | `anh/CD2.png` |
| PT1 | Gửi job lỗi tạm thời bằng `dotnet run --project src/MessageSender -- 1 tam-thoi` | Nack requeue, xử lý lại thành công rồi ack | `anh/PT1.png` |
| PT2 | Chạy `dotnet run --project src/MessageSender -- 1 json-loi` | Worker báo JSON sai định dạng và nack không requeue | `anh/PT2.png` |
| PT3a | Gửi request hợp lệ trong `requests.http` | API trả `202 Accepted`, `submissionId`, `Processing`, `statusUrl` | `anh/PT3a.png` |
| PT3b | Gửi request có `assignmentId: 0` hoặc trường bắt buộc rỗng | API trả `400 Bad Request`, không đưa job lên queue | `anh/PT3b.png` |
| PT4a | Quan sát queue khi worker đang chấm | Message chuyển sang unacknowledged, API không chờ chấm xong | `anh/PT4a.png` |
| PT4b | Quan sát log worker và queue sau khi chấm | Có kết quả chấm; worker ack và queue giảm về 0 | `anh/PT4b.png` |

## Bốn project chạy độc lập

| Project | Vai trò |
|---|---|
| `TaskQueueDemo/src/MessageSender` | Gửi JSON task mẫu vào RabbitMQ |
| `TaskQueueDemo/src/TaskProcessor` | Worker nhận task, xử lý rồi ack/nack |
| `AsyncQueueSubmissionSystem/src/Submission.Api` | Nhận bài, publish job và trả `202` |
| `AsyncQueueSubmissionSystem/src/Grading.Worker` | Chấm bài bất đồng bộ ở nền |

Nội dung gồm hai solution độc lập theo trình tự trong bài giảng:

1. `TaskQueueDemo`: mở connection/channel, khai báo queue, gửi JSON và xử lý bằng `BackgroundService`.
2. `AsyncQueueSubmissionSystem`: API nhận bài, đưa `GradingJobMessage` vào RabbitMQ rồi trả `202 Accepted`; `Grading.Worker` chấm bài riêng ở nền.

Cả hai solution dùng .NET 10 và `RabbitMQ.Client` 7.2.2. Queue và message đều được khai báo durable/persistent. Consumer tắt auto-ack; worker chỉ ack sau khi xử lý xong.

## 1. Khởi động RabbitMQ

Mở một terminal riêng và chạy lệnh trong bài giảng:

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Management UI: <http://localhost:15672> (đăng nhập `guest` / `guest`). Giữ terminal này mở trong lúc thực hành.

## 2. TaskQueueDemo — gửi và nhận công việc

Từ terminal thứ hai:

```powershell
cd "Trần Tuấn Anh - dtc245200615/Bai6/TaskQueueDemo"
dotnet run --project src/MessageSender -- 5
```

Lệnh trên gửi 5 JSON message vào `demo.task.queue`. Trước khi bật worker, xem queue trong UI hoặc chạy:

```powershell
docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged durable
```

Mở hai terminal riêng để chạy hai worker; worker thứ hai có tên `W2`:

```powershell
dotnet run --project src/TaskProcessor
```

```powershell
dotnet run --project src/TaskProcessor -- --Worker:Name=W2
```

Mỗi worker nhận một việc, chờ hai giây để mô phỏng xử lý rồi mới ack. Queue sẽ giảm dần; sau khi hoàn tất, `messages_ready` và `messages_unacknowledged` đều bằng 0.

Để xem lại trường hợp lỗi tạm thời và giao việc lại:

```powershell
dotnet run --project src/MessageSender -- 1 tam-thoi
```

Message được nack với `requeue: true` ở lần đầu và ack sau lần xử lý thành công tiếp theo. JSON lỗi định dạng bị nack với `requeue: false` để không lặp vô hạn.

Để thử message không phải JSON hợp lệ, chạy trong terminal khác:

```powershell
dotnet run --project src/MessageSender -- 1 json-loi
```

Worker sẽ ghi log lỗi parse và nack message với `requeue: false`.

## 3. EduSubmit — API trả 202, worker chấm ở nền

Giữ RabbitMQ chạy. Trong terminal API:

```powershell
cd "Trần Tuấn Anh - dtc245200615/Bai6/AsyncQueueSubmissionSystem"
dotnet run --project src/Submission.Api
```

Trong terminal khác, chạy worker:

```powershell
cd "Trần Tuấn Anh - dtc245200615/Bai6/AsyncQueueSubmissionSystem"
dotnet run --project src/Grading.Worker
```

Gửi request trong `AsyncQueueSubmissionSystem/requests.http` bằng REST Client, hoặc dùng PowerShell:

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body '{"assignmentId":6,"studentId":"SV001","answerText":"Bai lam mau de worker cham o nen."}'
```

API đưa job vào `edusubmit.grading.jobs` rồi trả `202 Accepted`, `submissionId`, `status` là `Processing` và `statusUrl`. Worker chờ hai giây, tính điểm minh họa theo độ dài câu trả lời và in kết quả; HTTP không chờ quá trình chấm xong.

Để quan sát hàng đợi trong lúc worker xử lý, dùng lệnh `rabbitmqctl` ở trên. Khi worker đang chấm, số `messages_unacknowledged` tăng; sau ack, message được gỡ khỏi queue.

`SubmissionStore` và điểm số chỉ là dữ liệu minh họa trong bộ nhớ/console. Bài này chưa lưu kết quả chấm dùng chung giữa API và worker, nên status endpoint chỉ trả `Processing`; bước cập nhật trạng thái qua database hoặc message là phần mở rộng sau.

## Cấu trúc

```text
bai6/
├── TaskQueueDemo/
│   ├── TaskQueueDemo.slnx
│   └── src/ (Messaging.Contracts, MessageSender, TaskProcessor)
└── AsyncQueueSubmissionSystem/
    ├── AsyncQueueSubmissionSystem.slnx
    ├── requests.http
    └── src/ (EduSubmit.Contracts, Submission.Api, Grading.Worker)
```
