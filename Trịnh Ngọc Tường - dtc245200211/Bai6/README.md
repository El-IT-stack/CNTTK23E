# Bài 6 – RabbitMQ và Worker Service

**Trịnh Ngọc Tường – dtc245200211 – CNTTK23E**

## 1. Mã nguồn và cấu trúc thư mục

| Thành phần | Vai trò |
|---|---|
| `TaskQueueDemo/src/Messaging.Contracts` | Hợp đồng `QueueNames` và `TaskMessage` |
| `TaskQueueDemo/src/MessageSender` | Project gửi công việc mẫu vào `demo.task.queue` |
| `TaskQueueDemo/src/TaskProcessor` | Worker Service (`BackgroundService`) nhận việc và `ACK`/`NACK` |
| `AsyncQueueSubmissionSystem/src/EduSubmit.Contracts` | Hợp đồng `MessagingNames` và 4 record (có `Priority = 1`) |
| `AsyncQueueSubmissionSystem/src/Submission.Api` | Web API tiếp nhận bài, kiểm tra đầu vào, publish RabbitMQ, trả `202` |
| `AsyncQueueSubmissionSystem/src/Grading.Worker` | Worker chấm bài nền, `prefetch = 1`, `autoAck = false`, `ACK` sau khi chấm |
| `AsyncQueueSubmissionSystem/src/Notification.Worker` | Worker minh họa bài tập BT4 nghe chung queue |
| `AsyncQueueSubmissionSystem/requests.http` | 9 ca kiểm thử HTTP, mỗi ca có `# Mong đợi: ...` |
| `anh/` | Ảnh chụp trực tiếp Windows Terminal + RabbitMQ Management cho `TaskQueueDemo`, `CD1`–`CD2`, `PT1`–`PT4`, `BT1`–`BT4` |
| `evidence/` | Log gốc từng phiên chạy của API, Worker và kết quả kiểm thử |

Yêu cầu môi trường: `.NET SDK 10`, Docker Desktop và ảnh `rabbitmq:3-management`. Tệp `.gitignore` loại trừ `bin/`, `obj/`, `.vs/`, `TestResults/`, `*.user`, `*.suo`.

## 2. Hướng dẫn chạy bài

Trên máy thực hành có broker hệ thống khác chạy ở cổng `5672`/`15672`, nên lần kiểm chứng dùng container RabbitMQ riêng ánh xạ sang cổng `5679`/`15679` (mặc định trong mã nguồn vẫn là `5672` khi chạy độc lập):

```powershell
docker run -d --name bai6-resubmit-rabbitmq -p 127.0.0.1:5679:5672 -p 127.0.0.1:15679:15672 rabbitmq:3-management
```

Trang quản trị RabbitMQ Management: `http://localhost:15679/#/queues` (tài khoản `guest`/`guest`).

### TaskQueueDemo (`MessageSender` + `TaskProcessor`)

Từ thư mục `Bai6/TaskQueueDemo`, build và chạy hai cửa sổ PowerShell riêng:

```powershell
dotnet build TaskQueueDemo.slnx
$env:RabbitMQ__Port="5679"
dotnet run --project src/MessageSender -- 5 "Cham bai" 3
```

```powershell
$env:RabbitMQ__Port="5679"
dotnet run --project src/TaskProcessor
```

![TaskQueueDemo – MessageSender gửi 5 việc và TaskProcessor xử lý ACK](anh/TaskQueueDemo.png)

### AsyncQueueSubmissionSystem (`Submission.Api` + `Grading.Worker`)

Từ thư mục `Bai6/AsyncQueueSubmissionSystem`, build và chạy API cùng Worker ở hai cửa sổ riêng:

```powershell
dotnet build AsyncQueueSubmissionSystem.slnx
$env:RabbitMq__Port="5679"
dotnet run --project src/Submission.Api --no-launch-profile -- --urls http://localhost:5001
```

```powershell
$env:RabbitMq__Port="5679"
$env:WORKER_NAME="W1"
dotnet run --project src/Grading.Worker
```

Mở [requests.http](AsyncQueueSubmissionSystem/requests.http) (9 ca, đều có dòng `# Mong đợi: ...`): `GET /`, `POST` hợp lệ (`202`), `GET` trạng thái (`200`), mã bài không tồn tại (`404`), thiếu `answerText` (`400`), JSON hỏng (`400`), `priority = 3` (`202`), `priority = 9` (`400`), và tắt broker (`500`).

## 3. Ba câu giải thích

### 1) Vì sao API trả `202 Accepted` thay vì `200 OK` kèm điểm?

`Submission.Api` chỉ tiếp nhận bài nộp, cấp `submissionId` ở trạng thái `"Processing"`, đẩy `GradingJobMessage` vào hàng đợi `edusubmit.grading.jobs` và trả `202 Accepted` kèm `statusUrl` sau vài mili giây. Việc chấm bài (tốn thời gian, ở đây giả lập 2 giây) được tách sang `Grading.Worker` xử lý bất đồng bộ ở nền, nên tại thời điểm nhận bài chưa có điểm để trả về. Phiên bản một chiều của Bài 6 chưa có cơ chế worker cập nhật lại `SubmissionStore`, nên `GET /api/submissions/{id}` vẫn trả `"Processing"` và dữ liệu trong bộ nhớ sẽ mất khi API khởi động lại.

```mermaid
flowchart LR
    A["1. Client POST /api/submissions (đồng bộ)"] --> B["2. API kiểm tra đầu vào, cấp mã Processing"]
    B --> C["3. Publish GradingJobMessage vào RabbitMQ"]
    C --> D["4. API trả 202 Accepted + statusUrl"]
    C -.-> E["5. Grading.Worker nhận, chấm rồi BasicAck (bất đồng bộ)"]
```

### 2) `Ready` và `Unacked` khác nhau thế nào?

- **`Ready`**: Số thông điệp đang nằm trong hàng đợi chờ một consumer rảnh tới nhận.
- **`Unacked`**: Số thông điệp broker đã giao cho một consumer xử lý nhưng chưa nhận được xác nhận (`BasicAckAsync`).

`Grading.Worker` bật `autoAck: false`, `prefetchCount: 1` và chỉ gọi `BasicAckAsync` sau khi chấm xong. Nếu worker tắt giữa chừng trước khi `ACK`, kết nối đóng lại và broker tự đưa thông điệp từ `Unacked` quay về `Ready` để giao cho worker khác với cờ `Redelivered = true` (`GIAO LAI`). Vì cơ chế này đảm bảo *at-least-once* (không mất việc nhưng có thể giao trùng nếu worker sập ngay sau khi chấm nhưng trước khi gói `ACK` tới broker), hệ thống thực tế cần xử lý chống trùng theo `SubmissionId`.

### 3) Vì sao `Notification.Worker` nghe chung queue không nhận tất cả bài?

Trong RabbitMQ, nhiều consumer cùng lắng nghe một queue (`edusubmit.grading.jobs`) tạo thành mô hình *competing consumers*: mỗi thông điệp chỉ được giao cho **một** consumer đang sẵn sàng để chia tải. Khi `Notification.Worker` nhận và `ACK` một bài, thông điệp đó bị xóa khỏi queue nên `Grading.Worker` không nhận được bài đó để chấm.

Muốn cả dịch vụ chấm bài và dịch vụ thông báo cùng nhận đủ thông điệp, cần dùng **fanout exchange** nối tới hai queue riêng (`grading.queue` và `notification.queue`), hoặc sau khi chấm xong `Grading.Worker` phát sự kiện `SubmissionGraded` lên fanout exchange để các dịch vụ quan tâm tự nhận bản sao trên queue riêng của mình:

```mermaid
flowchart LR
    API["Submission.Api"] --> EX["Fanout exchange"]
    EX --> GQ["grading.queue"]
    EX --> NQ["notification.queue"]
    GQ --> G["Grading.Worker"]
    NQ --> N["Notification.Worker"]
```

## 4. Chạy đúng – `CD1` và `CD2`

Các ảnh trong `anh/` được chụp trực tiếp trên màn hình Windows gồm cửa sổ PowerShell (hiển thị đường dẫn thư mục chứa MSSV `dtc245200211`, mã commit `git rev-parse --short HEAD` là `d3a72f46`, thao tác và kết quả thực tế) ghép cạnh Microsoft Edge mở trang `http://localhost:15679/#/queues`.

- **`CD1`**: API và `CD-W1` chạy cùng lúc; `POST` hợp lệ trả `202` (`submissionId: 1001`), `GET /api/submissions/1001` trả `200 Processing`, `CD-W1` chấm xong (`score=6, priority=3`) rồi `ACK`, tab Queues về `Ready = 0, Unacked = 0`.
- **`CD2`**: Tắt worker (`consumers = 0`), gửi `POST` mới (`submissionId: 1002`), API vẫn trả `202 Accepted` và tab Queues giữ `Ready = 1, Unacked = 0`.

![CD1 – API trả 202, Worker chấm rồi ACK, queue về 0](anh/CD1.png)

![CD2 – Worker tắt, API vẫn nhận 202 và Ready = 1](anh/CD2.png)

## 5. Bảng phá thử có ảnh (`PT1`–`PT4`)

Mặc định `Submission.Api` đã bật kiểm tra đầu vào (`StudentId`/`AnswerText` rỗng trả `400`). Để tái hiện đúng lỗi `PT1` của bản giáo trình gốc, bật biến môi trường `$env:Lab__LegacyMissingAnswer="true"` ở cả API và Worker, chạy xong xóa biến và purge queue thử nghiệm để trở về chế độ an toàn.

```powershell
# Bật chế độ tái hiện PT1
$env:Lab__LegacyMissingAnswer="true"
# Tắt chế độ Lab sau khi chụp ảnh
Remove-Item Env:Lab__LegacyMissingAnswer -ErrorAction SilentlyContinue
```

| Ca và thao tác | Dự đoán trước khi chạy | Kết quả thực tế | Giải thích | Ảnh |
|---|---|---|---|---|
| **PT1** – Bật `Lab__LegacyMissingAnswer=true` ở API và Worker, `POST` thiếu `answerText` | API trả `202`, Worker gặp `NullReferenceException`, không `ACK`, `Unacked = 1` | API trả `202` (`#1001`), Worker in `[LAB PT1] NullReferenceException: AnswerText null; chua ACK`, tab Queues `Ready = 0, Unacked = 1` (tắt Lab mặc định API trả `400`) | Khi bỏ kiểm tra đầu vào, thông điệp thiếu `answerText` lọt vào queue và làm Worker lỗi trước bước `ACK` nên bị kẹt ở `Unacked = 1` | ![PT1](anh/PT1.png) |
| **PT2** – Dừng broker (`docker stop bai6-resubmit-rabbitmq`) rồi `POST` | API lỗi `500 BrokerUnreachableException` | API trả `HTTP 500`, log có `RabbitMQ.Client.Exceptions.BrokerUnreachableException: None of the specified endpoints were reachable`, giao diện Management báo mất kết nối | API phụ thuộc trực tiếp vào RabbitMQ ở bước publish nên không thể nhận bài khi broker tắt | ![PT2](anh/PT2.png) |
| **PT3** – `PT3-W1` đang chấm (`60s`, chưa `ACK`), dừng `PT3-W1` rồi bật `PT3-W2` | Lúc đang chấm: `Unacked = 1`; dừng `W1`: trả về `Ready = 1`; bật `W2`: nhận `GIAO LAI` và chấm xong về `0` | `PT3-W1` giữ `#1002` với `Unacked = 1`; dừng `PT3-W1` queue về `Ready = 1, Consumers = 0`; bật `PT3-W2` nhận `#1002 ... GIAO LAI`, chấm `score=6` và `ACK` về `0` | Do dùng `autoAck: false`, khi kết nối của `W1` đóng trước lúc `ACK`, RabbitMQ trả thông điệp về `Ready` và giao lại cho `W2` | ![PT3a](anh/PT3a.png) ![PT3b](anh/PT3b.png) |
| **PT4** – Tắt Worker, gửi 3 bài liên tiếp, sau đó bật lại Worker | 3 lần `POST` đều trả `202`, `Ready = 3`; bật Worker chấm hết 3 bài về `Ready = 0` | 3 `POST` trả `202` (`#1003`, `#1004`, `#1005`), tab Queues `Ready = 3, Unacked = 0`; bật `PT4-W1` chấm đủ 3 bài (`score=6`), queue về `Ready = 0, Unacked = 0` | Hàng đợi bền giữ các bài nộp khi Worker tạm ngưng (tách rời thời gian), không mất bài nào | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |

## 6. Bài tập cuối chương (`BT1`–`BT4`) – chạy thực nghiệm và ảnh minh chứng

### BT1 (bắt buộc) – Trường `Priority` và kiểm tra đầu vào mặc định

- Thêm `int Priority = 1` ở cuối `SubmitAssignmentRequest` và `GradingJobMessage`.
- Chế độ mặc định kiểm tra `GET /` (`200`), `GET /api/submissions/999999` (`404`), thiếu `answerText` (`400`), JSON hỏng `{ abc` (`400`), `priority = 9` (`400`), và `priority = 3` (`202`, Worker `BT1-W1` in `[BT1-W1] Da cham submission 1006: score=8, student=dtc245200211, priority=3`).

![BT1 – Kiểm tra Priority 1–3, validate đầu vào mặc định và log Worker](anh/BT1.png)

### BT2 – Chạy 3 `Grading.Worker` cùng lúc với 10 bài nộp

Khởi chạy đồng thời `BT2-W1`, `BT2-W2`, `BT2-W3` (mỗi worker `prefetchCount = 1`, thời gian chấm `3s`) và gửi 10 bài (`#1007`–`#1016`):

| Worker | Mã bài đã chấm | Số bài |
|---|---|---|
| `BT2-W1` | `1007, 1010, 1013, 1016` | 4 |
| `BT2-W2` | `1008, 1011, 1014` | 3 |
| `BT2-W3` | `1009, 1012, 1015` | 3 |
| **Tổng** | **Không bài nào trùng** | **10** |

Giải thích: Ba worker lắng nghe cùng `edusubmit.grading.jobs` và đặt `prefetchCount = 1`, nên RabbitMQ chia đều từng việc cho worker đang rảnh (competing consumers), mỗi bài chỉ được chấm đúng một lần.

![BT2 – 3 Grading.Worker chia đều 10 bài, không trùng](anh/BT2.png)

### BT3 – Tắt Worker trước khi `ACK`, bật lại quan sát giao lại

Kết quả thực nghiệm trùng khớp với ca `PT3a`/`PT3b`: `PT3-W1` nhận `#1002` nhưng chưa `ACK` (`Ready = 0, Unacked = 1`); khi dừng `PT3-W1`, broker đưa `#1002` về `Ready = 1`; khi bật `PT3-W2`, worker nhận `[PT3-W2] Nhan #1002 (priority=1) GIAO LAI`, chấm xong và `ACK` đưa hàng đợi về `0`.

![BT3a – Trước khi tắt W1: Unacked = 1](anh/PT3a.png)

![BT3b – Sau khi tắt W1 và bật W2: giao lại và ACK về 0](anh/PT3b.png)

### BT4 – `Notification.Worker` nghe chung hàng đợi với `Grading.Worker`

Chạy đồng thời `BT4-Grading` và `Notification.Worker` trên cùng queue `edusubmit.grading.jobs` rồi gửi 8 bài (`#1017`–`#1024`):

- `BT4-Grading` chỉ nhận và chấm 4 bài: `1017, 1019, 1021, 1023`.
- `Notification.Worker` lấy mất 4 bài còn lại: `1018, 1020, 1022, 1024` (chỉ ghi nhật ký thông báo rồi `ACK`, nên 4 bài này không được chấm).
- **Đề xuất sửa**: Tách queue riêng qua **fanout exchange** (hoặc để `Grading.Worker` chấm xong mới phát sự kiện `SubmissionGraded` lên fanout exchange tới queue riêng của `Notification.Worker`), không để hai dịch vụ khác chức năng cạnh tranh cùng một queue.

![BT4 – Grading.Worker và Notification.Worker chia nhau cùng queue](anh/BT4.png)

## 7. Đối chiếu quy định nộp bài

| Tiêu chí | Điểm tối đa | Minh chứng trong bài |
|---|---|---|
| Chạy được | 4 | Đủ 4 project bắt buộc (`MessageSender`, `TaskProcessor`, `Submission.Api`, `Grading.Worker`) build 0 lỗi; ảnh `TaskQueueDemo.png`, `CD1.png`, `CD2.png` |
| Phá thử có ảnh | 2 | Đủ 4 ca `PT1`–`PT4` (`PT3a/PT3b`, `PT4a/PT4b`) nhúng trong bảng mục 5, mỗi ảnh có đường dẫn MSSV, commit `d3a72f46`, ảnh <= 1 MB |
| Giải thích | 2 | Trả lời đủ 3 câu ở mục 3 kèm 2 sơ đồ luồng Mermaid |
| `requests.http` | 1 | 9 ca kiểm thử (vượt mức tối thiểu 6 ca), mỗi ca có dòng `# Mong đợi: ...` |
| Git & PR | 1 | 10 commit sạch từ `upstream/main`, không có `bin/`/`obj/`/`.vs/`, chỉ sửa `Trịnh Ngọc Tường - dtc245200211/Bai6/` |
| Bài tập nâng cao | +0,5 | Đủ `BT1`–`BT4` đều có chạy thực nghiệm và ảnh minh chứng trong mục 6 |
