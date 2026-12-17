# Bài 6 · Hàng đợi RabbitMQ và Worker

**Lưu Quang Lực · dtc245200349 · CNTTK23E**

## Chạy trên Windows

Mở Docker Desktop, dùng .NET SDK 10 và PowerShell trong thư mục Bai6. RabbitMQ.Client 7.2.2. Broker 4.1 riêng dùng cổng 25673 và [trang quản trị](http://localhost:25674) cổng 25674 (guest / guest) để tránh trùng NotifyLab.

```powershell
dotnet build TaskQueueDemo
dotnet build AsyncQueueSubmissionSystem
# Máy đã có container bai6-luc
docker start bai6-luc
# Trên máy mới thay lệnh start bằng lệnh sau
# docker compose up -d
```

Chờ trang quản trị mở được. Chọn Queues and Streams. **Ready** là việc chờ giao. **Unacked** là việc đã giao, broker còn đợi xác nhận. Prefetch 1 giới hạn mỗi consumer giữ một việc chưa xác nhận.

### TaskQueueDemo

Gửi 5 việc trước. Mở hai cửa sổ khác chạy hai lệnh TaskProcessor, mỗi cửa sổ một lệnh. Chạy tiếp hai lệnh cuối ở cửa sổ gửi.

```powershell
dotnet run --project TaskQueueDemo/src/MessageSender -- 5
dotnet run --project TaskQueueDemo/src/TaskProcessor -- --Worker:Name=A
dotnet run --project TaskQueueDemo/src/TaskProcessor -- --Worker:Name=B
dotnet run --project TaskQueueDemo/src/MessageSender -- 1 tam-thoi
dotnet run --project TaskQueueDemo/src/MessageSender -- hong
```

![Năm việc chờ nhận](evidence/demo5.png)

A xử lý 1, 3, 5. B xử lý 2, 4. [Hàng đợi sau xử lý](evidence/empty.png). Mã TASK bắt đầu lại từ 0001 cho mỗi lần chạy sender.

### EduSubmit · ba cửa sổ

Giữ RabbitMQ đang chạy. Cửa sổ 1 chạy API, cửa sổ 2 chạy worker, cửa sổ 3 dùng VS Code với REST Client mở [requests.http](AsyncQueueSubmissionSystem/requests.http). Để thử tồn đọng, gửi bài trước khi mở worker.

```powershell
dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api
dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
```

```mermaid
sequenceDiagram
    Client->>API: 1. POST /api/submissions
    API->>RabbitMQ: 2. Cấp mã và gửi GradingJobMessage
    RabbitMQ-->>API: Xác nhận publish
    API-->>Client: 3. 202 Processing và statusUrl
    RabbitMQ->>Worker: 4. Giao bài để chấm
    Worker-->>RabbitMQ: 5. In điểm rồi ACK
```

**Vì sao 202?** API đã nhận bài và broker đã xác nhận việc gửi. Điểm có thể chưa có vì worker chạy độc lập. Với worker đang chạy, bước giao việc có thể diễn ra trước khi client nhận HTTP. GET theo Location vẫn trả Processing kể cả sau khi in điểm vì luồng một chiều chưa có sự kiện trả điểm. API lưu trạng thái trong RAM, mã bắt đầu lại khi khởi động lại. Không khởi động lại API khi còn bài tồn nếu cần đối chiếu mã.

**BT1.** Priority mặc định 1, nhận 1–3 và in trong log, chưa dùng để sắp thứ tự. Điểm theo độ dài từ 80, 40, 12 ký tự lần lượt là 10, 8, 6, còn lại 3.

![Ba lượt nộp đang chờ](evidence/ready3.png)

[Đủ bốn lượt nộp trước khi bật worker](evidence/ready4.png)

## BT2 · Chia 10 bài

Mở ba terminal, đặt `$env:WORKER_NAME="W1"` (đổi lần lượt W2, W3) rồi chạy Grading.Worker. Chờ cả ba báo Listening, gửi liên tiếp 10 POST hợp lệ.

| Worker | Mã bài đã chấm | Tổng |
|---|---|---:|
| W1 | 1005, 1008, 1011, 1014 | 4 |
| W2 | 1007, 1010, 1013 | 3 |
| W3 | 1006, 1009, 1012 | 3 |

Không trùng mã trong đợt này. Ba consumer cùng tranh việc, ai xác nhận xong sẽ có chỗ nhận tiếp. Phân bố có thể thay đổi theo tốc độ xử lý.

## BT3 · Giao lại

Dừng các worker. Trong terminal mới đặt `$env:GRADING_DELAY_SECONDS="90"`, chạy một worker, POST một bài. Khi thấy Nhan, dừng worker trước ACK. Bật W2 ở terminal khác.

![Đang chấm](evidence/unacked.png)
![Bài quay lại Ready](evidence/returned.png)
![W2 chấm xong](evidence/done.png)

Nếu worker hoàn tất xử lý nhưng mất kết nối trước khi ACK tới broker, việc có thể lặp lại. Khi lưu điểm thật cần chống ghi trùng theo mã bài.

## Phá thử TaskQueueDemo

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| Sender hong | Loại | nack, requeue=false | Không đọc được JSON |
| Sender 1 tam-thoi | Giao lại | A nack, B nhận GIAO LAI và ack | Mô phỏng lỗi chỉ khi giao lần đầu |
| Worker với --Worker:Queue=demo.other | Chờ sai nơi | [5 việc vẫn chờ](evidence/wrong.png) | QueueDeclare tạo hàng đợi riêng |
| Worker với --Worker:Durable=false | 406 | PRECONDITION_FAILED (406) | Thuộc tính khác hàng đợi đã có |

## Phá thử EduSubmit

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| Thiếu answerText | 400 | 400 | API kiểm tra trước khi gửi, tránh kẹt Unacked |
| JSON hỏng | 400 | 400 | Không đọc được body |
| Priority 9 | 400 | 400 | Vượt mức 3 |
| GET mã 99999 | 404 | 404 | Mã chưa có trong RAM |
| Tắt broker rồi POST | 503 | 503 | Không có xác nhận publish, API không trả 202 |
| Dừng worker trước ACK | Giao lại | W2 chấm lại việc 1015, điểm 6 | Broker trả việc chưa ACK về queue |

## BT4 · Hai dịch vụ cùng nghe một hàng đợi

Chỉ chạy `dotnet run --project AsyncQueueSubmissionSystem/src/Notification.Worker` trong thí nghiệm này. Bật cùng W2 và gửi bốn bài. W2 chấm 1016, Notification ghi nhật ký rồi ACK các bài 1017, 1018, 1019. Ba bài sau không được chấm vì hai consumer chia việc trên cùng hàng đợi.

Đề xuất giữ queue lệnh chấm riêng cho Grading.Worker. Sau khi chấm, worker phát SubmissionGraded qua fanout exchange. Gắn hai queue độc lập cho thông báo và kiểm toán để mỗi dịch vụ nhận một bản sao.

## Minh chứng

- [Build demo](evidence/build.txt) và [build EduSubmit](evidence/edu-build.txt)
- [Log các tiến trình và HTTP](evidence/run.txt) có tiền tố tên tiến trình. Lỗi 406 và phản hồi 400, 404, 503 là các ca chủ động thử.
- Các ca HTTP chạy bằng trình kiểm thử với dữ liệu tương đương requests.http. Trên máy thử, broker được tạo bằng docker run với cùng ánh xạ cổng như compose.yaml.
