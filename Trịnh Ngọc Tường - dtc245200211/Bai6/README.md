# Bài 6 – RabbitMQ và Worker Service

Trịnh Ngọc Tường – DTC245200211 – CNTTK23E

## Chạy ứng dụng

Cần .NET 10 và RabbitMQ localhost, AMQP 5672, trang quản trị 15672.
Từ AsyncQueueSubmissionSystem, mở Terminal riêng cho API và từng Worker.

```powershell
dotnet run --project src/Submission.Api --no-launch-profile -- --urls http://localhost:5001
```

```powershell
$env:WORKER_NAME="W1"
dotnet run --project src/Grading.Worker
```

requests.http dùng cổng 5001 vì 5000 đã được ứng dụng khác sử dụng.
Chỉ chạy một API trên mỗi cổng. Đổi WORKER_NAME thành W2, W3 trong các cửa sổ khác cho BT2.

## Luồng xử lý

1. Sinh viên POST bài nộp.
2. API kiểm tra dữ liệu, cấp mã và lưu Processing.
3. API gửi GradingJobMessage vào RabbitMQ.
4. API trả 202 và statusUrl sau khi gửi thành công.
5. Worker nhận bài, chấm rồi ACK.

HTTP 202 thể hiện đã tiếp nhận, việc chấm tiếp tục ở nền.
Ready là số thông điệp chờ giao. Unacked là số đã giao nhưng chưa xác nhận.
GET vẫn trả Processing sau khi chấm vì bản cơ bản chưa có vòng phản hồi từ Worker.
SubmissionStore nằm trong bộ nhớ, mất khi khởi động lại API.

## Tạo lại thí nghiệm

Thí nghiệm dùng queue riêng edusubmit.bai6.evidence và API cổng 5016 để không lẫn với các consumer đang chạy.
Đã thêm biến RabbitMq__QueueName cho API và Worker, mặc định vẫn là edusubmit.grading.jobs.
Các script cần RabbitMQ guest/guest để đọc Management API. Chạy từ thư mục cá nhân, khi cổng 5016 trống và queue thử nghiệm rỗng.

```powershell
dotnet build Bai6/AsyncQueueSubmissionSystem -p:BaseOutputPath=bin/Practice/
python Bai6/scripts/run-practice.py
```

Script tạo các tiến trình thử và dừng chúng khi kết thúc. Không dừng API/Worker người dùng đang chạy.
scripts/recheck-bt3.py chạy lại riêng BT3, chờ số liệu quản trị cập nhật. Không chạy hai script đồng thời.
Log và JSON nằm trong evidence. Queue durable còn sau khi thử, các thông điệp thử đã được xử lý.

## 6. BT2 – Ba Worker, mười bài

Ba Worker có prefetch 1, thời gian chấm 2 giây. Mười POST trả 202.

| Worker | SubmissionId đã chấm | Tổng |
|---|---|---|
| W1 | 1001, 1004, 1007, 1010 | 4 |
| W2 | 1002, 1005, 1008 | 3 |
| W3 | 1003, 1006, 1009 | 3 |

Tổng 10 bài, không mã trùng trong log hoàn tất. Các consumer cạnh tranh cùng queue.
Worker sẵn sàng nhận việc tiếp theo. Tỷ lệ phân chia có thể thay đổi theo thời điểm ACK.
Ba worker chấm đồng thời, thời gian lý thuyết khoảng 8 giây so với 20 giây cho một worker, chưa tính HTTP và khởi động.

![BT2 – log thực tế](images/bt2.png)

Log gốc BT2-W1.log, BT2-W2.log, BT2-W3.log và số liệu BT2-finished.json nằm trong evidence.

## 7. BT3 – Tắt Worker trước ACK

W1 chấm trong 30 giây. Khi nhận bài, Ready 0 và Unacked 1.
Script chấm dứt tiến trình W1 trước ACK, đợi broker cập nhật rồi bật W2.
W2 nhận lại bài với cờ GIAO LAI và chấm thành công.
Xem BT3-before.json, BT3-after.json, BT3-W1.log và BT3-W2.log.

![BT3 – giao lại](images/bt3.png)

autoAck false giữ thông điệp đến khi có ACK. Khi kết nối đóng, broker có thể giao lại.
Nếu xử lý đã xong nhưng ACK chưa đến broker, có thể xử lý trùng. Hệ thống thật cần chống trùng bằng SubmissionId.

## 8. BT4 – Notification nghe chung queue

Đã thêm Notification.Worker vào solution. Chạy cùng một Grading.Worker, gửi 8 bài thử.

| Consumer | SubmissionId đã nhận | Tổng |
|---|---|---|
| Grading | 1012, 1014, 1016, 1018 | 4 |
| Notification | 1013, 1015, 1017, 1019 | 4 |

Hai consumer chia nhau thông điệp. Những bài Notification ACK không được Grading chấm.
Chỉ dùng bài thử cho ca này. Chạy Notification bằng dotnet run --project src/Notification.Worker.

![BT4 – chia việc](images/bt4.png)

Đề xuất fanout exchange và hai queue riêng để cả hai dịch vụ nhận bản sao.

```mermaid
flowchart LR
 API[Submission.Api] --> EX[Fanout Exchange]
 EX --> GQ[grading.queue]
 EX --> NQ[notification.queue]
 GQ --> GW[Grading.Worker]
 NQ --> NW[Notification.Worker]
```

Nếu cần thông báo điểm, Grading phát SubmissionGraded sau khi chấm và Notification nghe queue sự kiện đó.
Fanout ở trên minh họa cùng nhận sự kiện nộp bài. Bài này mới đề xuất kiến trúc theo BT4, chưa triển khai fanout.

## Minh chứng

## Phá thử

| Thao tác | Dự đoán trước khi chạy | Kết quả thực tế | Giải thích |
|---|---|---|---|
| POST thiếu answerText | 400 | 400, validation.json | Kiểm tra đầu vào tại API |
| POST priority 9 | 400 | 400, validation.json | Chỉ nhận priority 1–3 |
| Tắt Worker trước ACK | Trả thông điệp về Ready | Ready 1, Unacked 0, W2 nhận GIAO LAI | Kết nối đóng khi chưa ACK |
| Notification nghe chung queue | Chia bài giữa hai consumer | Mỗi consumer nhận 4 trong 8 bài | Competing consumers |

GET / trả 200 và mã bài không tồn tại trả 404 đã được kiểm tra trong evidence/validation.json.
Build bốn project thành công, 0 lỗi, còn cảnh báo NU1900 do không truy cập được dữ liệu kiểm tra lỗ hổng NuGet.

## Đối chiếu trước khi nộp

Đã có BT2–BT4, ảnh, log, bảng phá thử và requests.http có hơn 6 ca.
bin/ và obj/ đã được bỏ theo dõi trong Git, vẫn giữ trên máy và được .gitignore loại trừ.
Các commit mới nối tiếp lịch sử commit theo bước đã có, không tạo lại lịch sử giả.
PR theo đề có tên Bai6 - DTC245200211 - Trịnh Ngọc Tường. Chưa tạo hoặc đẩy PR trong công việc này.

PNG được kết xuất từ log thực tế và JSON broker, không phải ảnh chụp giao diện.
Các tệp gốc được giữ kèm để đối chiếu. Management API cập nhật có độ trễ.
Không dùng số liệu ví dụ trong PDF làm kết quả thực nghiệm.
