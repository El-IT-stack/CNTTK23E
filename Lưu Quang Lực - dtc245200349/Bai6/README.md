# Bài 6 · Hàng đợi RabbitMQ và Worker

**Lưu Quang Lực · dtc245200349 · CNTTK23E**

## Bảng phá thử PT1–PT4 và kết quả chạy đúng

Ảnh chụp ngày 17/12/2026 tại commit `8af195ae`. Các số trong bảng thuộc hàng đợi `edusubmit.grading.jobs`. RabbitMQ Bài 6 dùng cổng quản trị 25674 vì 15672 đang dành cho NotifyLab.

| Ca | Thao tác | Dự đoán | Kết quả | Ảnh |
|---|---|---|---|---|
| CD1 | Gửi bài có priority 3 | API nhận, worker chấm | POST trả 202 cho bài 1001. W1 chấm 6 điểm. GET sớm trước khi POST hoàn tất trả 404. | ![CD1](anh/CD1.png) |
| CD2 | Xem Queues sau khi chấm | Hết việc | Ready 0, Unacked 0 sau ACK. | ![CD2](anh/CD2.png) |
| PT1 | Bật BAI6_LAB=1, bỏ answerText | 202, việc bị giữ | API nhận bài 1002. Worker báo thiếu answerText và không ACK nên Unacked 1. | ![PT1](anh/PT1.png) |
| PT2 | Dừng bai6-luc rồi POST hợp lệ ở chế độ thử nghiệm | Không kết nối được | HTTP 500, BrokerUnreachableException. Đã bật lại broker. | ![PT2](anh/PT2.png) |
| PT3 | Đặt GRADING_DELAY_SECONDS=120 rồi dừng W1 trước ACK. Bật W2 | Broker giao lại | Bài 1005 chuyển từ Unacked 1 sang Ready 1. W2 in GIAO LAI, chấm 6 điểm và ACK. Cả hai bộ đếm về 0. | ![PT3a](anh/PT3a.png) ![PT3b](anh/PT3b.png) |
| PT4 | Dừng W2, gửi ba bài rồi bật lại | Ba bài chờ được xử lý | Ba POST trả 202. Khi không có consumer, Ready 3. W2 chấm các bài 1006, 1007, 1008, mỗi bài 6 điểm. Ready và Unacked về 0. | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |

Sau PT2, dừng worker PT1 và chạy W1 với BAI6_LAB=0 để từ chối bài thiếu dữ liệu trước khi đo PT3. Các bảng và log trong thư mục evidence thuộc đợt thử trước, có mã bài riêng.

## Kiểm tra cơ chế RabbitMQ trong mã nguồn

- [MessageSender](TaskQueueDemo/src/MessageSender/Program.cs) và [RabbitMqPublisher](AsyncQueueSubmissionSystem/src/Submission.Api/RabbitMqPublisher.cs) khai báo queue bền (`durable: true`, `exclusive: false`, `autoDelete: false`), gửi thông điệp với `Persistent = true` và chờ publisher confirm. Queue bền giữ khai báo sau khi broker khởi động lại. Persistent yêu cầu lưu thông điệp bền vững.
- [TaskProcessor](TaskQueueDemo/src/TaskProcessor/QueueWorker.cs) và [Grading.Worker](AsyncQueueSubmissionSystem/src/Grading.Worker/Program.cs) khai báo cùng thuộc tính với bên gửi. `BasicQosAsync` mặc định đặt prefetch 1 cho từng consumer. Khi một việc chưa ACK, consumer đó chưa nhận thêm việc. TaskProcessor từ chối cấu hình 0 vì giá trị đó bỏ giới hạn.
- Với `autoAck: false`, worker gọi `BasicAckAsync` sau khi xử lý xong, chỉ xác nhận delivery tag hiện tại. Bản sửa ngày 18/12 ghi thêm dòng ACK sent sau khi gửi ACK. PT3 minh họa việc giao lại nếu mất kết nối trước ACK. TaskProcessor dùng NACK có requeue cho lỗi tạm lần đầu và không requeue cho JSON hỏng.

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
## Ba câu giải thích

1. **Vì sao POST trả 202 Accepted thay vì 200 OK?** Yêu cầu nộp bài gồm hai giai đoạn. API chờ RabbitMQ xác nhận đã nhận thông điệp rồi trả `202 Accepted` kèm `submissionId`, trạng thái `Processing` và đường dẫn tra cứu trong `Location`. Lúc đó việc chấm có thể chưa bắt đầu và vẫn có thể thất bại. `200 OK` biểu thị yêu cầu đã được thực hiện thành công, còn `202` diễn đạt rõ công việc đã được tiếp nhận và đang chờ xử lý. PT4 minh họa điều này bằng ba phản hồi 202 khi chưa có worker. Khi gọi GET theo Location, API trả 200 vì thao tác tra cứu đã hoàn tất, ngay cả khi trạng thái vẫn là Processing.
2. **Ready và Unacked khác nhau thế nào?** Ready đếm việc chờ giao. Unacked đếm việc đã giao nhưng chưa được xác nhận. Nếu worker mất kết nối trước ACK, broker có thể giao lại. Cần chống chấm trùng theo mã bài khi lưu kết quả.
3. **Vì sao thêm worker giúp chia tải nhưng không gửi được bản sao cho mọi dịch vụ?** Các consumer cùng queue cạnh tranh từng việc. Muốn thông báo và kiểm toán đều nhận kết quả thì phát sự kiện qua fanout tới hai queue riêng.

## Thực hành nộp lại

Trong PowerShell đặt `$env:BAI6_LAB="1"` ở cả API và worker để tái hiện PT1 và PT2. Khi thiếu answerText, API vẫn gửi việc, worker báo lỗi và giữ việc chưa ACK. Khi RabbitMQ tắt và kết nối mới thất bại, API trả 500 BrokerUnreachableException. Chỉ dùng chế độ này trong thử nghiệm. Chạy thường kiểm tra đầu vào và trả 400 hoặc 503 tương ứng. Bảng EduSubmit ở trên ghi lần chạy thường.

Chạy `./CD1.ps1` với PowerShell 7 sau khi build, khi chưa mở API và worker. Dùng `Get-Job | Receive-Job -Keep` trong phiên đó để xem log. Đóng phiên thử nghiệm trước khi khởi động API mới.
