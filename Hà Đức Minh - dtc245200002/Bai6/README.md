# Bài 6 – RabbitMQ Worker

**Sinh viên:** Hà Đức Minh  
**MSSV:** DTC245200002  
**Lớp:** CNTTK23E

## 1. Nội dung và cấu trúc

Bài làm minh họa RabbitMQ với hai luồng thực hành: hàng đợi tác vụ dùng `TaskProcessor` và hệ thống nộp bài `EduSubmit` xử lý bất đồng bộ.

Bốn project chạy được là `MessageSender`, `TaskProcessor`, `Submission.Api` và `Grading.Worker`; `Messaging.Contracts` và `EduSubmit.Contracts` là hai project class library chứa message dùng chung.

```text
Bai6/
├── src/
│   ├── Messaging.Contracts/    # hợp đồng TaskQueueDemo
│   ├── MessageSender/          # gửi 5 task JSON
│   ├── TaskProcessor/          # worker nhận task, ACK sau xử lý
│   ├── EduSubmit.Contracts/    # DTO và tên queue EduSubmit
│   ├── Submission.Api/         # nhận bài, trả 202 Accepted
│   └── Grading.Worker/         # lấy job, chấm và ACK
├── anh/                        # ảnh CD1, CD2, PT1–PT4
├── requests.http               # 8 ca kiểm thử REST
├── README.md
└── TaskQueueDemo.slnx
```

## 2. Yêu cầu và khởi động

- .NET 9 SDK.
- Docker Desktop đang chạy.
- RabbitMQ.Client `7.2.2`.

```powershell
docker run --name edusubmit-rabbitmq -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Nếu container đã tồn tại:

```powershell
docker start edusubmit-rabbitmq
```

RabbitMQ Management dùng tài khoản `guest/guest` tại <http://localhost:15672>.

## 3. Chạy bốn project

### 3.1. TaskQueueDemo

Mở hai terminal và chạy worker trước:

```powershell
dotnet run --project .\src\TaskProcessor\TaskProcessor.csproj
dotnet run --project .\src\MessageSender\MessageSender.csproj
```

`MessageSender` gửi 5 message JSON vào queue `demo.task.queue`. `TaskProcessor` đặt `autoAck: false`, `prefetchCount: 1` và chỉ ACK sau khi `Task.Delay` hoàn thành; dừng worker giữa chừng sẽ làm message chưa ACK được RabbitMQ giao lại.

Kiểm tra queue:

```powershell
docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged durable
```

### 3.2. EduSubmit

Mở hai terminal và chạy worker, API:

```powershell
dotnet run --project .\src\Grading.Worker\Grading.Worker.csproj
dotnet run --project .\src\Submission.Api\Submission.Api.csproj --urls http://localhost:5000
```

Mở `requests.http` bằng VS Code REST Client và chạy lần lượt các request. Request hợp lệ trả `202 Accepted`; worker chấm bài nền rồi mới ACK queue `edusubmit.grading.jobs`.

## 4. Ba câu giải thích

1. `autoAck: false` giúp message chỉ được xác nhận sau khi xử lý thành công, nên khi worker dừng giữa chừng RabbitMQ có thể giao lại message chưa ACK.
2. `prefetchCount: 1` giới hạn mỗi worker nhận một message chưa hoàn tất, nhờ đó nhiều worker chia sẻ công việc công bằng hơn.
3. `Submission.Api` trả `202 Accepted` ngay sau khi publish job, còn `Grading.Worker` chấm ở tiến trình nền và ACK sau khi chấm xong để API không phải chờ lâu.

## 5. Bảng phá thử và kết quả

Khi hoàn thiện hồ sơ, mỗi ảnh trong bảng phải được chụp tại đúng thư mục có MSSV và phải thể hiện thao tác, kết quả, đường dẫn thư mục cùng mã commit ngắn lấy bằng `git rev-parse --short HEAD`.

| Mã | Thao tác | Dự đoán | Kết quả thực tế | Ảnh minh chứng |
|---|---|---|---|---|
| CD1 | Gửi bài hợp lệ bằng `POST /api/submissions` | `202 Accepted`, có `submissionId` | `202 Accepted`, trạng thái `Processing` và có `statusUrl` | [CD1](anh/CD1.png) |
| CD2 | Gửi 5 task rồi quan sát `TaskProcessor` | Worker nhận task và ACK sau xử lý | 5 task được xử lý, log có `ACK`, queue còn 0 message chờ | [CD2](anh/CD2.png) |
| PT1 | POST thiếu `studentId` | `400 Bad Request` | API từ chối vì `studentId` rỗng | [PT1](anh/PT1.png) |
| PT2 | POST thiếu `answerText` | `400 Bad Request` | API từ chối vì `answerText` rỗng | [PT2](anh/PT2.png) |
| PT3a | GET submission ID không tồn tại | `404 Not Found` | API trả `404 Not Found` | [PT3a](anh/PT3a.png) |
| PT3b | POST `assignmentId` sai kiểu dữ liệu | `400 Bad Request` | API trả `400 Bad Request` do JSON binding lỗi | [PT3b](anh/PT3b.png) |
| PT4a | PUT vào endpoint chỉ hỗ trợ POST/GET | `405 Method Not Allowed` | API trả `405 Method Not Allowed` | [PT4a](anh/PT4a.png) |
| PT4b | POST JSON không hợp lệ | `400 Bad Request` | API trả `400 Bad Request` | [PT4b](anh/PT4b.png) |

## 6. Build và kiểm tra Git

```powershell
dotnet build .\TaskQueueDemo.slnx --configuration Release
git status --short
git rev-parse --short HEAD
```

Không commit thư mục `bin/` và `obj/`; các thư mục này đã được loại khỏi Git bằng `.gitignore` .NET.

Có thể chạy `powershell -ExecutionPolicy Bypass -File .\tools\verify-submission.ps1` để kiểm tra nhanh số ca request, file build bị theo dõi và kích thước ảnh trước khi tạo PR.

Tên PR cần dùng: **Bai6 - DTC245200002 - Hà Đức Minh**. PR mới chỉ được chứa thư mục `Hà Đức Minh - dtc245200002/Bai6/`; PR cũ cần đóng sau khi PR mới đã được tạo.

