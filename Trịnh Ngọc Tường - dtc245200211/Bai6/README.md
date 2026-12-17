# Bài 6 – RabbitMQ và Worker Service

Báo cáo thực hành đối chiếu trang 65 của [PDF Bài 6](../Bai6_Hang-doi-RabbitMQ-Worker_Bai-giang.pdf).

## Phần 2 – TaskQueueDemo

Từ thư mục Bai6/TaskQueueDemo, build và chạy bên gửi.

```powershell
dotnet build TaskQueueDemo.slnx
dotnet run --project src/MessageSender -- 5
```

Mở Terminal khác trong cùng thư mục, chạy bên nhận.

```powershell
dotnet run --project src/TaskProcessor
```

MessageSender gửi công việc vào demo.task.queue. TaskProcessor xử lý xong mới ACK.
Khi chưa có consumer, công việc nằm chờ trong Ready.

![Gửi và nhận đủ 5 công việc](images/01-taskqueue-gui-nhan.png)

Ảnh cho thấy TASK-0001 đến TASK-0005 được gửi và xử lý thành công.
Luyện tập ưu tiên bằng dotnet run --project src/MessageSender -- 3 gap 3.

## Phần 3 – EduSubmit và BT1

API nhận bài, đưa vào edusubmit.grading.jobs rồi trả 202. Grading.Worker chấm trong 2 giây.

![Nộp bài trả HTTP 202 cùng statusUrl](images/03-api-202.png)

![Hàng đợi có 4 bài chờ, Unacked bằng 0](images/02-rabbitmq-ready-4.png)

Ảnh Ready bằng 4 được chụp trước khi bật Worker, thể hiện API vẫn tiếp nhận khi dịch vụ chấm chưa chạy.

![Worker đã chấm bài và hàng đợi về 0](images/04-worker-cham-xong.png)

BT1 thêm Priority ở cuối SubmitAssignmentRequest và GradingJobMessage, mặc định bằng 1.
API chỉ nhận mức 1–3, Worker in Priority trong log.
Priority của BT1 dùng để truyền dữ liệu và hiển thị, chưa cấu hình thứ tự ưu tiên của RabbitMQ.

![Priority 3 được chấp nhận bằng HTTP 202](images/05-priority-3-202.png)

![Priority 9 bị từ chối bằng HTTP 400](images/06-priority-9-400.png)

## Kiểm thử HTTP theo yêu cầu

Mở [requests.http](AsyncQueueSubmissionSystem/requests.http) bằng REST Client, chọn Send Request.
Lấy submissionId từ POST để thay vào GET trạng thái vì mã thay đổi theo các lần nộp và khởi động API.

| Ca | Kết quả mong đợi | Minh chứng hiện có |
|---|---|---|
| GET / | 200 | evidence/validation.json |
| POST hợp lệ | 202 và statusUrl | images/03-api-202.png |
| GET trạng thái bài vừa nộp | 200, Processing | Ca số 3, thay mã trước khi gửi |
| GET mã không tồn tại | 404 | evidence/validation.json |
| Thiếu answerText | 400 | evidence/validation.json |
| JSON hỏng | 400 | Ca số 6, chưa có log riêng |
| Priority 3 | 202 | images/05-priority-3-202.png |
| Priority 9 | 400 | images/06-priority-9-400.png |
| Tắt RabbitMQ rồi POST | Dự kiến 500 ở bản hiện tại | Ca số 9, chưa chạy trên broker dùng chung |

Ca tắt RabbitMQ có ghi chú trong requests.http. Chưa chạy vì broker đang phục vụ ứng dụng khác.
API chưa chuyển lỗi kết nối thành 503 nên publish thất bại dự kiến trả 500.

## Sơ đồ luồng 5 bước

```mermaid
flowchart LR
    A["1. Sinh viên POST bài"] --> B["2. API kiểm tra và lưu Processing"]
    B --> C["3. Gửi vào RabbitMQ"]
    C --> D["4. API trả 202 và statusUrl"]
    C --> E["5. Worker chấm và ACK"]
```

Sau khi publish, phản hồi HTTP và Worker xử lý độc lập. Worker có thể bắt đầu chấm trước khi client nhận phản hồi.

## Đối chiếu 5 tiêu chí chấm điểm

| Tiêu chí | Điểm | Nội dung đối chiếu |
|---|---|---|
| Chạy được | 4 | Build 0 lỗi, TaskQueueDemo gửi/nhận, API 202, Worker chấm, BT1 Priority và 400 |
| requests.http | 2 | 9 ca, có các ca bắt buộc và ghi chú broker tắt |
| Giải thích | 2 | HTTP 202, sơ đồ 5 bước, Ready/Unacked, bảng BT2 và trả lời BT4 |
| Phá thử | 1 | Bảng 4 cột, 4 tình huống, có thiếu answerText |
| Git và PR | 1 | Hơn 8 commit theo bước, bin/obj được ignore, cần PR đúng tên |

PDF dùng cổng 5000. Máy thực hành dùng 5001 vì 5000 đã được ứng dụng khác sử dụng.
Build dùng đầu ra bin/Practice để tránh DLL bị khóa bởi API đang chạy.
Ảnh 01–06 trong images là bản sao nguyên vẹn từ ảnh chụp giao diện trong anh.
Ảnh bt2.png, bt3.png và bt4.png được kết xuất từ log và JSON thực nghiệm trong evidence.
Hạn nộp theo thông báo của lớp. Phần dưới trình bày cách chạy, giải thích và kết quả BT2–BT4.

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
