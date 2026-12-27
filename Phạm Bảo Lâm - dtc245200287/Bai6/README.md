# Bài 6 - Hàng đợi RabbitMQ và Worker Service

Mã sinh viên: **dtc245200287**
Mã commit lúc ghi nhận minh chứng: **2b7eac4**

## Cấu trúc

- `TaskQueueDemo/`: producer `MessageSender`, hợp đồng `Messaging.Contracts`, consumer `TaskProcessor` dùng `BackgroundService`, ACK/NACK thủ công và prefetch.
- `AsyncQueueSubmissionSystem/`: `Submission.Api`, `Grading.Worker` và `EduSubmit.Contracts` dùng chung.
- `AsyncQueueSubmissionSystem/requests.http`: health check, nộp bài, trạng thái, 404, dữ liệu thiếu/sai và priority.
- `anh/`: ảnh minh chứng chạy thực tế.

## Chạy nhanh

Mở terminal tại `Bai6/AsyncQueueSubmissionSystem`:

```powershell
docker compose up -d
dotnet restore .\AsyncQueueSubmissionSystem.slnx
dotnet build .\AsyncQueueSubmissionSystem.slnx --no-restore
dotnet run --project .\src\Submission.Api --urls http://localhost:5000
```

Mở hai terminal khác tại cùng thư mục để chạy worker và kiểm tra RabbitMQ:

```powershell
dotnet run --project .\src\Grading.Worker
docker compose ps
```

RabbitMQ management UI: <http://localhost:15672> (guest/guest). Hàng đợi: `edusubmit.grading.jobs`.

Chạy mẫu TaskQueueDemo:

```powershell
cd ..\TaskQueueDemo
dotnet restore .\TaskQueueDemo.slnx
dotnet build .\TaskQueueDemo.slnx --no-restore
dotnet run --project .\src\MessageSender -- 5 "Cham bai" 1
dotnet run --project .\src\TaskProcessor
```

API trả `202 Accepted` cùng `submissionId` và `statusUrl` ngay khi publish thành công. Worker chấm nền, sau đó ACK; worker dừng thì thông điệp bền vững vẫn nằm trong RabbitMQ. `priority` hợp lệ là 1–3; giá trị khác hoặc thiếu trường bắt buộc trả 400. Trạng thái trong bản thực hành được giữ trong bộ nhớ và API hiện trả `Processing`; lưu kết quả Graded vào cơ sở dữ liệu nằm ngoài phạm vi bài giảng.

`202` có nghĩa API đã tiếp nhận việc nhưng chưa có kết quả chấm. Thời gian xử lý được chuyển sang worker; client tra cứu sau bằng `statusUrl`. Trong RabbitMQ, **Ready** là số message đang chờ được giao, **Unacked** là số đã giao cho worker nhưng chưa ACK.

## Luồng xử lý

```text
Client --POST--> Submission.Api --JSON persistent--> RabbitMQ queue
  <--202 + ID--                         |
                                        v
                               Grading.Worker --ACK--> queue xóa message
```

Năm bước: (1) client gửi POST; (2) API kiểm tra request, cấp ID và publish message bền; (3) API trả 202 + status URL; (4) RabbitMQ giao việc cho worker đang rảnh; (5) worker chấm xong mới ACK để xóa message. Nếu worker tắt, RabbitMQ giữ message ở Ready cho đến khi consumer hoạt động lại.

## Phá thử

| Thao tác | Dự đoán | Kết quả thực tế | Giải thích |
|---|---|---|---|
| POST thiếu `answerText` | 400, không vào queue | HTTP 400 `assignmentId, studentId va answerText la bat buoc.` | API kiểm tra đầu vào trước khi publish |
| Gửi priority = 9 | 400, không vào queue | HTTP 400 `priority chi nhan 1..3.` | Priority giới hạn 1–3 |
| JSON sai `{ abc` | 400, không vào queue | HTTP 400 từ Minimal API | Body không giải mã được thành request |
| GET ID 9999 | 404 | HTTP 404 `submission not found` | Store không tìm thấy ID |
| Dừng Worker, gửi 3 bài | API trả 202; Ready = 3, Unacked = 0 | Đo thật: 3 request trả 202; queue `edusubmit.grading.jobs` có Ready 3, Consumers 0 | Producer và consumer tách thời gian |
| Bật Worker lại | Ba bài được xử lý, queue về 0 | Đo thật: worker xử lý ID 1002–1004; Ready 0, Unacked 0 | ACK sau xử lý xóa message khỏi queue |
| Dừng RabbitMQ rồi POST | API trả lỗi broker, không báo nhận bài | Đo thật: HTTP 503 `RabbitMQ unavailable`; worker ghi `[WARN]` và `[RETRY]` | Broker không sẵn sàng thì API không nhận job |
| Khởi động lại RabbitMQ | API/Worker hồi phục; bài mới được xử lý | Đo thật: RabbitMQ healthy, GET `/` 200, POST 202; log `[RECOVERED]`; queue Ready 0, Unacked 0 | Automatic recovery kết nối lại consumer |

## Bài tập cuối chương

- **BT1 (bắt buộc):** `Priority` được thêm cuối request và message, mặc định 1; API chấp nhận 1–3, trả 400 ngoài dải hoặc thiếu dữ liệu; worker ghi priority ra log. Hai ca priority 3/9 có trong `AsyncQueueSubmissionSystem/requests.http`.
- **BT2:** Worker có `BasicQos(prefetchCount: 1)` để mỗi consumer chỉ giữ một bài chưa ACK. Gửi 10 POST trong khi ba tiến trình W1/W2/W3 chạy. Kết quả thực tế:

  | Worker | Submission IDs | Số bài |
  |---|---|---:|
  | W1 | 1008, 1011, 1014 | 3 |
  | W2 | 1009, 1012, 1015 | 3 |
  | W3 | 1007, 1010, 1013, 1016 | 4 |

  Tổng 10 ID duy nhất; queue Ready 0, Unacked 0. Lượt chạy sau có thể chia khác nhau.
- **BT4:** Nhiều consumer trên cùng một queue là competing consumers: mỗi message được giao cho một consumer, do đó `Notification.Worker` có thể lấy bài khỏi `Grading.Worker`. Nếu nhiều dịch vụ phải nhận cùng một sự kiện, phát `SubmissionGraded` qua fanout exchange và tạo một queue riêng cho mỗi dịch vụ.

API/Worker hiện theo phạm vi bài giảng một chiều: worker ghi điểm ra log và ACK, còn endpoint trạng thái giữ `Processing`; lưu kết quả Graded vào API/CSDL là phần mở rộng.

## Ảnh minh chứng

| Ảnh | Nội dung |
|---|---|
| ![CD1 - Restore và build sạch](anh/CD1.png) | Restore và build hai solution |
| ![CD2 - Docker, RabbitMQ, API, Worker](anh/CD2.png) | Trạng thái dịch vụ và client |
| ![PT1 - Request hợp lệ và lỗi](anh/PT1.png) | POST hợp lệ và lỗi/thiếu dữ liệu |
| ![PT2 - ID không tồn tại, định dạng sai](anh/PT2.png) | HTTP 400/404 |
| ![PT3a - Queue tích lũy khi dừng Worker](anh/PT3a.png) | Worker dừng, queue Ready tăng |
| ![PT3b - Worker xử lý queue](anh/PT3b.png) | Worker bật lại, xử lý việc tồn |
| ![PT4a - RabbitMQ tạm dừng](anh/PT4a.png) | Log lỗi/kết nối lại |
| ![PT4b - RabbitMQ phục hồi](anh/PT4b.png) | Hệ thống hoạt động ổn định sau phục hồi |
