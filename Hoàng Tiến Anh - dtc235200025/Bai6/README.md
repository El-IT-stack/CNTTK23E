# Bài 6 — RabbitMQ và Worker Service

**Hoàng Tiến Anh — dtc235200025**, lớp CNTT K23E.
Bản nộp lại theo [README repository lớp](https://github.com/PTUDPTK23/CNTTK23E/blob/main/README.md).

## Cấu trúc và chạy bài

| Project bắt buộc | Vai trò |
|---|---|
| `TaskQueueDemo/src/MessageSender` | Gửi công việc JSON persistent |
| `TaskQueueDemo/src/TaskProcessor` | Worker xử lý công việc, prefetch=1, ACK/NACK |
| `AsyncQueueSubmissionSystem/src/Submission.Api` | API nhận bài, publish và trả 202 + Location |
| `AsyncQueueSubmissionSystem/src/Grading.Worker` | Chấm bài nền 2 giây, log MSSV, ACK sau chấm |

Hai project Contracts cung cấp hợp đồng; `Shared/QueueWorker.cs` dùng chung vòng đời consumer.
`Notification.Worker` là phần nâng cao, chỉ bật khi thử competing consumers.
Cần .NET SDK 10 và Docker Desktop đang chạy. Tại thư mục `Hoàng Tiến Anh - dtc235200025/Bai6/`:

```powershell
./scripts/Start-RabbitMq.ps1
dotnet build TaskQueueDemo/TaskQueueDemo.slnx
dotnet build AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx
dotnet run --project TaskQueueDemo/src/TaskProcessor
# Terminal khác:
dotnet run --project TaskQueueDemo/src/MessageSender -- 2
```

```powershell
dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api -- --urls http://localhost:5000
# Terminal khác:
$env:WORKER_NAME='W1'
dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
```

Gửi các request trong `requests.http`. Trang quản trị: http://localhost:15672,
`guest` / `guest`, tab **Queues**, hàng `edusubmit.grading.jobs`.
Worker log `Da cham submission ... student=dtc235200025`, chấm 2 giây mỗi bài.
Độ dài answerText ≥80/40/12 ký tự lần lượt được 10/8/6 điểm, còn lại 3 điểm.

## Chế độ tái hiện lỗi PT1, PT2 trong bài giảng

Mặc định API kiểm tra thiếu nội dung và trả 400; broker không sẵn sàng trả 503.
Để tái hiện đúng hai lỗi trong yêu cầu nộp lại, **chỉ khi thí nghiệm** đặt biến sau
trong cả terminal API và terminal Grading.Worker, rồi khởi động lại hai chương trình:

```powershell
$env:Lab__SlideFaults='true'
$env:ASPNETCORE_ENVIRONMENT='Development'
```

PT1: API bỏ qua kiểm tra answerText để trả 202; worker phát hiện thiếu nội dung,
log lỗi và cố ý bỏ ACK/NACK để quan sát Unacked=1 (lỗi quên ACK).
PT2: API ném lại lỗi kết nối để ASP.NET trả 500, log BrokerUnreachableException.
Đây là chế độ mô phỏng lỗi có chủ đích, không phải cách xử lý khuyến nghị.
Kết thúc PT1, dừng worker lỗi và bật worker bình thường để NACK bỏ thông điệp hỏng.
Kết thúc PT2, bật broker và bỏ chế độ lỗi trong mọi terminal:

```powershell
docker compose start rabbitmq
Remove-Item Env:Lab__SlideFaults -ErrorAction SilentlyContinue
Remove-Item Env:ASPNETCORE_ENVIRONMENT -ErrorAction SilentlyContinue
```

## Bảng chạy đúng và phá thử

Ảnh chụp cửa sổ thật, viền vuông, PNG ≤1 MB, có thao tác, kết quả,
đường dẫn chứa MSSV và đầu ra `git rev-parse --short HEAD`.
Tám ảnh được chụp ngày 2026-12-18 trên commit `70246de1` (đầu ra git hiện trong từng ảnh). Các commit sau lưu ảnh và báo cáo; mã thực thi tương ứng đã nằm trong commit này.
Log, phản hồi HTTP và trạng thái queue được lưu trong [kết quả chạy](evidence/resubmission/results.json).

| Ca | Thao tác | Dự đoán trước khi chạy | Kết quả quan sát | Ảnh |
|---|---|---|---|---|
| CD1 | Build hai solution, chạy MessageSender và TaskProcessor | Build 0 lỗi; mỗi việc được xử lý và ACK | Hai solution 0 lỗi/0 cảnh báo; sender gửi 2 việc, processor xử lý đủ; queue 0/0 | ![CD1](anh/CD1.png) |
| CD2 | Bật API, Grading.Worker; POST hợp lệ | HTTP 202 trước khi chấm xong; worker chấm rồi ACK | 202 Processing; log Da cham có MSSV; Ready=0, Unacked=0 | ![CD2](anh/CD2.png) |
| PT1 | Bật Lab__SlideFaults=true ở API/worker; POST thiếu answerText | API vẫn 202; worker lỗi, bỏ ACK nên Unacked=1 | 202, worker log thiếu nội dung; Ready=0, Unacked=1 | ![PT1](anh/PT1.png) |
| PT2 | Giữ API chế độ lỗi; docker compose stop rabbitmq; POST hợp lệ | HTTP 500, BrokerUnreachableException | Không publish được; 500, log BrokerUnreachableException; bật lại broker sau thử | ![PT2](anh/PT2.png) |
| PT3 | Tăng delay W1 lên 120 giây, POST; kill W1 trước ACK, bật W2 | Unacked=1 → Ready=1; W2 nhận GIAO LAI | Trước kill: 0/1; sau kill: 1/0; W2 nhận lại cùng ID, chấm và ACK về 0/0 | ![PT3a](anh/PT3a.png) ![PT3b](anh/PT3b.png) |
| PT4 | Tắt worker; POST 3 bài; bật lại worker | 202 ×3, Ready=3; worker xử lý hết về 0 | Trước bật: Ready=3, Unacked=0; sau bật: đủ 3 dòng Da cham, Ready=Unacked=0 | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |

Lệnh tăng thời gian để đủ chụp PT3a:

```powershell
$env:GRADING_DELAY_SECONDS='120'
$env:WORKER_NAME='W1'
dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
# Kill đúng PID worker W1 sau khi thấy Nhan và Unacked=1.
# Terminal W2, bỏ biến delay để quay về 2 giây:
Remove-Item Env:GRADING_DELAY_SECONDS -ErrorAction SilentlyContinue
$env:WORKER_NAME='W2'
dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
```

## Ba câu giải thích

### 1. Vì sao API trả 202? Hàng đợi có làm chấm nhanh hơn không?

202 Accepted nghĩa là đã tiếp nhận để xử lý sau, chưa phải đã có điểm.
API serialize bài thành JSON, publish persistent vào queue durable, chờ publisher confirm
rồi trả 202 và Location/statusUrl. Worker xử lý độc lập và ACK sau khi chấm.
Chấm một bài vẫn mất 2 giây; hàng đợi chuyển thời gian chờ khỏi kết nối HTTP,
giúp API không phải chờ worker. Thời gian HTTP vẫn phụ thuộc kết nối broker và tải.
Luồng bài 6 là một chiều: GET vẫn Processing sau khi worker in điểm; chưa có callback
hay CSDL cập nhật kết quả. Store API là bộ nhớ, mất khi API khởi động lại.

### 2. Ready, Unacked, ACK/NACK và giao lại khác nhau thế nào?

Ready là thông điệp chờ giao; Unacked là đã giao nhưng consumer chưa xác nhận.
prefetch=1 giới hạn mỗi worker giữ một việc chưa ACK. ACK sau khi chấm giúp tránh
mất việc khi worker chết giữa chừng. Khi kết nối worker đóng trước ACK, RabbitMQ
đưa việc về Ready rồi giao lại; worker log GIAO LAI theo cờ Redelivered (PT3).
Quên cả ACK lẫn NACK khiến thông điệp kẹt ở Unacked (PT1).
Bản bình thường NACK requeue=false với dữ liệu hỏng, requeue=true với lỗi tạm.
Durable queue + persistent message + volume giữ dữ liệu qua khởi động broker;
publisher confirms kiểm tra broker đã nhận. Vẫn có thể xử lý trùng nếu đã chấm nhưng
chết trước ACK: đây là at-least-once, cần idempotency theo SubmissionId khi dùng thực tế.

### 3. Khi worker tắt thì sao? Nhiều worker hoặc Notification cùng queue nhận thế nào?

Khi broker còn hoạt động nhưng worker tắt, API vẫn publish và trả 202;
ba bài nằm Ready=3, Unacked=0. Bật lại worker, các bài được xử lý dần về 0 (PT4).
Nhiều worker cùng queue chia nhau công việc, mỗi lần giao chỉ một consumer nhận;
prefetch=1 giúp worker rảnh nhận việc tiếp. Notification.Worker cùng queue cũng
tranh nhận và ACK, nên một số bài chỉ được notification nhận mà không được chấm.
Muốn mọi bên đều nhận sự kiện, cần exchange fanout và queue riêng cho mỗi bên,
hoặc phát SubmissionGraded sau khi chấm; không dùng chung queue công việc chấm.

## HTTP và phần nâng cao

`requests.http` có ít nhất 6 request, mỗi request có `# Mong đợi: ...`;
ghi riêng các request phụ thuộc chế độ lỗi và thao tác stop/start broker.
Priority nhận 1–3; priority=9 trả 400. Worker in priority; riêng TaskProcessor
priority=3 xử lý 1 giây. Queue chưa khai báo x-max-priority nên priority trong
payload không thay đổi thứ tự giao của RabbitMQ.

Thực nghiệm nâng cao trước đó: 3 worker xử lý 10 bài không trùng (4/3/3), 8,21 giây;
Notification và Grading chia 6 bài thành 3/3. [Log và kết quả](evidence/20261217-102236/results.json).
Chạy bộ thử mặc định: `python scripts/Run-Lab.py` khi hai queue rỗng và không có consumer khác.
Script không purge queue và chỉ dừng các tiến trình chính nó tạo.

## Chạy lại và chụp minh chứng

Cần Python với `pip install playwright pillow` và Chrome cài ở đường dẫn mặc định.
Chạy trong PowerShell hiển thị trên desktop bình thường, hai queue rỗng,
không còn API/consumer khác:

```powershell
./scripts/Capture-Resubmission.ps1
```

Script chạy lệnh thật và chụp toàn màn hình terminal cạnh tab Queues, đặt góc cửa sổ
vuông bằng Windows DWM. Nếu ảnh đen hoặc quá 1 MB, script dừng và báo lỗi.
Chỉ dừng tiến trình do script tạo; không purge queue.
Muốn chỉ kiểm tra chức năng: đặt `$env:LAB_CAPTURE='0'` trước khi chạy;
JSON ghi `screenshotCaptured=false` và không tạo ảnh minh chứng.
Sau thử: `Remove-Item Env:LAB_CAPTURE -ErrorAction SilentlyContinue`.

## Git và PR nộp lại

Nhánh `bai6-nop-lai-dtc235200025` dựa trên main mới của lớp, từ 8 commit.
Chỉ thay đổi `Hoàng Tiến Anh - dtc235200025/Bai6/`; `.gitignore` loại bin/obj/.vs.
PR mới mang tiêu đề **Bai6 - dtc235200025 - Hoàng Tiến Anh**.
PR cũ [#301](https://github.com/PTUDPTK23/CNTTK23E/pull/301) đã merge và ở trạng thái đóng.
