# Bài 6 - RabbitMQ và Worker Service

**Sinh viên:** Thào A Pông - dtc245200592  
**Tiêu đề PR:** `Bai6 - DTC245200592 - Thào A Pông`

## Ba câu giải thích

### 1. Vì sao Submission.Api trả HTTP 202 trước khi chấm xong?

API chỉ xác nhận message đã được publish vào durable queue của RabbitMQ, sau đó trả `202 Accepted`; worker xử lý độc lập nên request HTTP không phải đợi việc chấm hoàn tất.

### 2. Ready và Unacked khác nhau thế nào?

`Ready` là message đang chờ consumer; `Unacked` là message đã giao cho consumer nhưng chưa được xác nhận. Grading.Worker dùng `prefetch=1` và manual ACK để chỉ nhận một bài mỗi lượt, nên trạng thái Unacked có thể quan sát trong RabbitMQ Management.

### 3. Vì sao có thể thấy `GIAO LAI` và vì sao cần xử lý lặp an toàn?

Nếu worker ngắt kết nối khi message chưa ACK, RabbitMQ đưa message về Ready và giao lại cho consumer khác; đây là ngữ nghĩa at-least-once, nên ứng dụng thực tế cần xử lý idempotent theo SubmissionId để tránh tác dụng phụ bị lặp.

## Bốn project

| Project | Vai trò |
|---|---|
| `MessageSender` | Gửi task mẫu tới queue `demo.task.queue`. |
| `TaskProcessor` | Worker xử lý task mẫu với manual ACK. |
| `Submission.Api` | Nhận bài tại `POST /api/submissions`, publish vào queue chấm bài và trả 202. |
| `Grading.Worker` | Chấm message nền, ACK khi hoàn tất; để message thiếu `answerText` ở trạng thái Unacked để minh họa lỗi. |

## Chạy dự án

Cần .NET 10 SDK và Docker Desktop. Tại thư mục `Bai6`, chạy RabbitMQ:

```powershell
docker compose up -d
docker compose ps
```

Mở các terminal riêng và chạy API, worker chấm, worker task mẫu:

```powershell
dotnet run --project .\src\Submission.Api
```

```powershell
dotnet run --project .\src\Grading.Worker
```

```powershell
dotnet run --project .\src\TaskProcessor
```

API chạy tại `http://localhost:5203`; RabbitMQ Management ở `http://localhost:15672` với tài khoản demo `guest` / `guest`. Gửi task mẫu bằng lệnh sau trong một terminal riêng:

```powershell
dotnet run --project .\src\MessageSender -- 3 "Task minh hoa" 2
```

Để kiểm tra API, mở `requests.http` trong VS Code và bấm **Send Request** ở từng request. Grading.Worker minh họa đối chiếu chuỗi `answerText` với `expectedAnswer`; project không chạy mã nguồn tùy ý.

## Bảng chạy đúng và phá thử

Chụp toàn cửa sổ bằng `Win + Shift + S`; ảnh phải thấy thao tác, kết quả, đường dẫn có MSSV và mã commit lấy bằng `git rev-parse --short HEAD`. Lưu PNG/JPG tối đa 1 MB trực tiếp trong `anh/` và thay ảnh trong bảng bằng liên kết tương ứng.

| Mã | Thao tác | Kết quả đối chiếu | Ảnh |
|---|---|---|---|
| CD1 | Chạy API, Grading.Worker, TaskProcessor; gửi 3 task bằng MessageSender; mở RabbitMQ Management, tab Queues | Hai queue được khai báo; Ready và Unacked nhìn thấy được | ![CD1](anh/CD1.png) |
| CD2 | Gửi request 2 khi worker hoạt động | HTTP 202; worker chấm xong và ACK; queue trở về Ready 0, Unacked 0 | ![CD2](anh/CD2.png) |
| PT1 | Gửi request 3 bị thiếu `answerText` | API trả 202; worker báo lỗi; Unacked = 1 | ![PT1](anh/PT1.png) |
| PT2 | Dừng RabbitMQ rồi gửi request 4 | HTTP 500, response nêu `BrokerUnreachableException` | ![PT2](anh/PT2.png) |
| PT3a | Gửi request 5, dừng Grading.Worker khi message đang Unacked | Unacked chuyển về Ready sau khi worker ngắt | ![PT3a](anh/PT3a.png) |
| PT3b | Bật worker khác để nhận lại message | Log có `GIAO LAI`; message được xử lý và ACK | ![PT3b](anh/PT3b.png) |
| PT4a | Dừng worker rồi gửi lần lượt request 6, 7, 8 | RabbitMQ hiển thị Ready = 3 | ![PT4a](anh/PT4a.png) |
| PT4b | Bật Grading.Worker và chờ ba bài hoàn tất | Ready giảm từ 3 về 0; worker ACK đủ ba bài | ![PT4b](anh/PT4b.png) |

## Dọn queue giữa các ca phá thử

PT1 cố ý giữ message thiếu `answerText` ở Unacked. Sau khi chụp PT1, dừng Grading.Worker; trong RabbitMQ Management mở queue `edusubmit.grading.queue` và chọn Purge Messages trước khi chạy PT2/PT3. Trước PT4, kiểm tra queue không còn message cũ để Ready = 3 chỉ đếm đúng ba bài của ca này.

## Ghi chú Git/PR

Đường dẫn nộp: `Thào A Pông - dtc245200592/Bai6/`. Tạo PR mới tới nhánh `main` với tiêu đề `Bai6 - DTC245200592 - Thào A Pông`; đóng PR Bài 6 cũ sau khi PR mới đã được tạo.


