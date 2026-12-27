# Bài 6 · RabbitMQ và Worker Service

MSSV: `dtc245200107` · Sinh viên: **Hoàng Thị Kiều Anh**

Hai phần thực hành bám theo bài giảng: `TaskQueueDemo` dùng RabbitMQ và Worker Service; `AsyncQueueSubmissionSystem` chuyển chấm bài EduSubmit sang xử lý nền.

## Cấu trúc

```text
Bai6/
├── anh/                              # CD1, CD2, PT1, PT2, PT3a/b, PT4a/b
├── TaskQueueDemo/
│   └── src/ MessageSender, TaskProcessor, Messaging.Contracts
└── AsyncQueueSubmissionSystem/
    └── src/ Submission.Api, Grading.Worker, EduSubmit.Contracts
```

Bốn chương trình cần chạy/chấm là `MessageSender`, `TaskProcessor`, `Submission.Api`, `Grading.Worker`; hai project `*.Contracts` định nghĩa message dùng chung. `.gitignore` loại `bin/`, `obj/`, `.vs/`.

## Yêu cầu và khởi động

- .NET SDK 10, Docker Desktop đang chạy.
- RabbitMQ.Client 7.2.2; `dotnet build` sẽ restore package.
- Trong PowerShell, vào thư mục `Bai6` của sinh viên:

```powershell
cd "D:\PTUDPT\Code_demo\Hoàng Thị Kiều Anh - dtc245200107\Bai6"
```

Khởi động broker trong cửa sổ 1:

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Trang quản trị `http://localhost:15672`, tài khoản `guest` / `guest`. Tab **Queues and Streams** hiển thị `Ready` (đang chờ) và `Unacked` (đã giao cho consumer, chưa ACK).

Build cả hai solution:

```powershell
dotnet build .\TaskQueueDemo\TaskQueueDemo.slnx
dotnet build .\AsyncQueueSubmissionSystem\AsyncQueueSubmissionSystem.slnx
```

## Phần 2 · PI 6.2 · TaskQueueDemo

Queue `demo.task.queue` được cả producer và worker khai báo durable với cùng tham số. `MessageSender` chuyển `TaskMessage` thành JSON UTF-8 và publish persistent. `TaskProcessor` là Worker Service, consume với `autoAck:false`, prefetch 1; chỉ ACK sau khi xử lý xong. Lỗi tạm được NACK/requeue; JSON lỗi bị NACK bỏ.

Cửa sổ 2: gửi 5 việc khi worker chưa chạy:

```powershell
dotnet run --project .\TaskQueueDemo\src\MessageSender -- 5
```

RabbitMQ sẽ hiện Ready = 5. Cửa sổ 3: chạy worker:

```powershell
dotnet run --project .\TaskQueueDemo\src\TaskProcessor
```

Chờ log `Xong TASK-... -> ack`; queue về Ready = 0, Unacked = 0. Đây là minh chứng **CD1** (gửi) và **CD2** (nhận/ACK), chụp lại theo quy định ảnh bên dưới.

## Phần 3 · PI 6.3 · EduSubmit chấm nền

Cửa sổ API:

```powershell
dotnet run --project .\AsyncQueueSubmissionSystem\src\Submission.Api
```

Cửa sổ worker:

```powershell
dotnet run --project .\AsyncQueueSubmissionSystem\src\Grading.Worker
```

API lắng nghe cổng 5000. Chạy các ca trong `AsyncQueueSubmissionSystem/requests.http` bằng REST Client. POST hợp lệ trả `202 Accepted` sau khi publish `GradingJobMessage`; worker chấm sau đó, in điểm rồi ACK. Demo chỉ lưu trạng thái trong bộ nhớ và chưa có callback cập nhật điểm về API nên GET có thể còn `Processing`.

## Ba câu giải thích

1. **Vì sao POST trả 202?** API đã nhận trách nhiệm và đưa job vào broker nhưng chưa có điểm. HTTP không chờ worker chấm; client nhận `submissionId`/`statusUrl` để hỏi lại.
2. **Ready và Unacked khác nhau thế nào?** `Ready` là message còn trong queue chưa giao; `Unacked` là message worker đã nhận nhưng chưa ACK/NACK. Worker dừng trước ACK thì broker đưa delivery về Ready để giao lại.
3. **Ba worker hoặc hai consumer cùng queue hoạt động ra sao?** RabbitMQ chia mỗi delivery cho một consumer tại một thời điểm (competing consumers), không broadcast cho mọi consumer. Thêm worker tăng năng lực xử lý; nếu nhiều dịch vụ đều cần sự kiện, dùng exchange fanout và queue riêng cho từng dịch vụ.

## Bảng phá thử

Ảnh phải là ảnh chụp thao tác chạy thật của sinh viên. Mỗi ảnh hiển thị thao tác, kết quả, terminal có đường dẫn `Hoàng Thị Kiều Anh - dtc245200107/Bai6`, và mã commit ngắn từ `git rev-parse --short HEAD`. Chụp toàn cửa sổ bằng `Win + Shift + S`; lưu PNG/JPG dưới 1 MB trong `anh/`. Không dùng ảnh của người khác, ảnh slide hoặc ảnh dựng.

| Ca | Thao tác | Kết quả quan sát cần ghi | Ảnh minh chứng |
|---|---|---|---|
| PT1 | Gửi POST thiếu `answerText`; worker vẫn chạy | API trả 202; worker log lỗi; broker có Unacked = 1 vì consumer chưa ACK/NACK | ![PT1](anh/PT1.png) |
| PT2 | Dừng RabbitMQ rồi POST hợp lệ | API trả 500; terminal API ghi `BrokerUnreachableException`; không có xác nhận publish | ![PT2](anh/PT2.png) |
| PT3 | Dừng W1 giữa lúc chấm, bật W2 | Trước: Unacked = 1 (PT3a). Sau: Ready = 1 rồi W2 nhận cùng ID với `GIAO LAI` (PT3b) | ![PT3a](anh/PT3a.png) ![PT3b](anh/PT3b.png) |
| PT4 | Dừng worker, gửi ba bài, bật worker lại | Ready = 3 / Unacked = 0 (PT4a); xử lý đủ ba bài, Ready = 0 / Unacked = 0 (PT4b) | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |

### Chụp ảnh chạy đúng

- **CD1.png:** terminal ở thư mục `Bai6` chạy `MessageSender -- 5`, hiện 5 dòng gửi; đồng thời RabbitMQ thấy `demo.task.queue` Ready = 5, Unacked = 0.
- **CD2.png:** terminal TaskProcessor có dòng nhận và ACK; RabbitMQ thấy queue `demo.task.queue` Ready = 0, Unacked = 0.

### Chụp bốn ca phá thử

Mỗi ảnh PT là một capture riêng, tên chính xác `PT1.png`, `PT2.png`, `PT3a.png`, `PT3b.png`, `PT4a.png`, `PT4b.png`. Sắp xếp cửa sổ thao tác/kết quả trước; chạy capture helper từ thư mục `Bai6` trong fork:

```powershell
.\Capture-Proof.ps1 -Name CD1
.\Capture-Proof.ps1 -Name CD2
.\Capture-Proof.ps1 -Name PT1
.\Capture-Proof.ps1 -Name PT2
.\Capture-Proof.ps1 -Name PT3a
.\Capture-Proof.ps1 -Name PT3b
.\Capture-Proof.ps1 -Name PT4a
.\Capture-Proof.ps1 -Name PT4b
```

Helper chụp toàn màn hình và thêm dải thông tin có đường dẫn sinh viên cùng kết quả `git rev-parse --short HEAD`; ảnh được lưu vào `anh/` dưới dạng PNG, tự thu nhỏ nếu cần để dưới 1 MB. Chụp đủ 8 ảnh trước khi commit ảnh để cả bộ ghi cùng một mã commit của phiên bản code.

**PT1 — API nhận bài thiếu đáp án, worker lỗi:** để API và worker chạy. Trong `requests.http`, chạy request 7 (thiếu `answerText`). Chụp REST Client có 202, terminal worker báo `LOI cham bai`, RabbitMQ `edusubmit.grading.jobs` có Unacked = 1. Sau capture, dừng worker và purge queue để xóa message cố tình chưa ACK.

**PT2 — broker tắt:** dừng RabbitMQ bằng Ctrl+C ở cửa sổ broker. Khi API còn chạy, gửi POST hợp lệ (request 2). Chụp status 500 trong REST Client cùng exception ở terminal API. Khởi động lại broker sau capture; nếu API/worker mất kết nối, khởi động lại hai tiến trình.

**PT3a/PT3b — giao lại:** bật broker sạch, API và W1. Trong terminal W1 đặt delay 10 giây trước khi chạy:

```powershell
$env:GRADING_DELAY_SECONDS="10"
$env:WORKER_NAME="W1"
dotnet run --project .\AsyncQueueSubmissionSystem\src\Grading.Worker
```

Gửi một POST hợp lệ. Khi queue hiện Unacked = 1, chụp PT3a. Dừng W1 bằng Ctrl+C, refresh RabbitMQ để thấy Ready = 1/Unacked = 0. Chạy W2 với delay mặc định 2 giây; chụp PT3b khi log cùng submission ID ghi `GIAO LAI` và message được ACK.

**PT4a/PT4b — backlog:** dừng tất cả worker, gửi ba POST hợp lệ. Chụp PT4a khi Ready = 3/Unacked = 0. Bật worker lại; chụp PT4b khi log đủ ba submission đã chấm và queue Ready = 0/Unacked = 0.

Helper dùng thao tác chụp toàn màn hình tương đương yêu cầu `Win + Shift + S`; sau mỗi ảnh mở file và kiểm tra chữ, thao tác, kết quả, đường dẫn MSSV và commit hash còn đọc được.

## requests.http

`requests.http` có các ca và dòng `# Mong đợi:` cho health check, POST 202, Priority hợp lệ, Priority ngoài 1–3, hỏi trạng thái, 404, PT1 thiếu `answerText`, và JSON hỏng. PT2 được ghi chú gửi POST hợp lệ khi broker đã dừng.

## Git và PR

- Chỉ thêm nội dung trong `Hoàng Thị Kiều Anh - dtc245200107/Bai6/`.
- Không commit `bin/`, `obj/`, `.vs/`; `.gitignore` .NET đã có.
- Tối thiểu 8 commit theo các bước thực hành.
- Tạo PR mới tiêu đề `Bai6 - dtc245200107 - Hoàng Thị Kiều Anh`; đóng PR cũ sau khi PR mới được tạo.
