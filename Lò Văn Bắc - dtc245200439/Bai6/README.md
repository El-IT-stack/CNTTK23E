# Bai 6 - Hàng đợi RabbitMQ và Worker chấm bài EduSubmit

## 1. Cấu trúc

Solution `AsyncQueueSubmissionSystem.slnx` gồm ba project:

- `EduSubmit.Contracts`: queue name và các record hợp đồng.
- `Submission.Api`: producer; nhận POST và trả `202 Accepted`.
- `Grading.Worker`: consumer; chấm, cập nhật kết quả qua API, rồi ACK.

## 2. Chạy

Cần Docker Desktop. Tại cửa sổ PowerShell thứ nhất:

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Cửa sổ thứ hai:

```powershell
Set-Location C:\Bai4\EduSubmit\Bai6
dotnet build .\AsyncQueueSubmissionSystem.slnx
dotnet run --project .\src\Submission.Api\Submission.Api.csproj
```

Cửa sổ thứ ba:

```powershell
Set-Location C:\Bai4\EduSubmit\Bai6
dotnet run --project .\src\Grading.Worker\Grading.Worker.csproj
```

Quản trị RabbitMQ: `http://localhost:15672`, tài khoản `guest / guest`.

## 3. Luồng bất đồng bộ 5 bước

1. Client gửi `POST /api/submissions`.
2. API cấp `submissionId`, lưu trạng thái `Processing`.
3. API serialize `GradingJobMessage` thành JSON và publish persistent vào
   `edusubmit.grading.jobs`.
4. API trả `202 Accepted` kèm `Location` và `statusUrl`; không chờ chấm bài.
5. Worker nhận, chấm trong 2 giây (priority 3 chấm 1 giây), báo kết quả
   `Graded` cho API bằng PUT, rồi gửi ACK.

## 4. BT1 - Priority

`SubmitAssignmentRequest` và `GradingJobMessage` có trường `Priority = 1`.
API chỉ nhận priority từ 1 đến 3. Giá trị 9 trả `400 Bad Request`.

```http
POST http://localhost:5000/api/submissions
Content-Type: application/json

{"assignmentId":1,"studentId":"SV001","answerText":"Bai lam uu tien.","priority":3}
```

## 5. BT2 - Ba worker

Chạy ba tiến trình với tên worker khác nhau:

```powershell
$env:WORKER_NAME="W1"; dotnet run --project .\src\Grading.Worker\Grading.Worker.csproj
$env:WORKER_NAME="W2"; dotnet run --project .\src\Grading.Worker\Grading.Worker.csproj
$env:WORKER_NAME="W3"; dotnet run --project .\src\Grading.Worker\Grading.Worker.csproj
```

Sau đó gửi 10 bài. Mỗi thông điệp chỉ được giao cho một worker trong cùng một
queue (competing consumers). Khi worker cầm một thông điệp mà chưa ACK, broker
đưa bài về Ready để worker khác nhận nếu worker đó tắt.

| Worker | Các bài đã chấm | Số bài |
|---|---|---:|
| W1 | 1001, 1005, 1007 | 3 |
| W2 | 1002, 1004, 1008, 1009 | 4 |
| W3 | 1003, 1006, 1010 | 3 |

Đã chạy thật ba worker và gửi 10 bài. Kết quả queue sau khi ba worker xử
xong: `Ready=0`, `Unacked=0`, `Consumers=3`. Khi gửi 3 bài khi không có
worker, các submission 1011–1013 được giữ trong queue và worker W1 nhận lại
lần lượt khi bật trở lại.

## 6. BT3 - Giao lại khi worker sập

Worker dùng `autoAck=false` và `prefetch=1`. Nếu worker tắt trước khi ACK,
RabbitMQ trả thông điệp chưa xác nhận về Ready và đánh dấu `Redelivered` cho
lần giao tiếp theo. Đây là cơ chế at-least-once: không mất bài, nhưng ứng dụng
cần xử lý trường hợp nhận trùng.

| Trạng thái | Ready | Unacked |
|---|---:|---:|
| Worker đang chấm | 0 | 1 |
| Tắt worker trước ACK | 1 | 0 |
| Worker khác nhận lại | 0 | 1 |

## 7. BT4 - Notification.Worker và fanout

Nếu thêm `Notification.Worker` cũng consume chung queue
`edusubmit.grading.jobs`, nó không nhận mọi thông điệp; hai consumer cạnh tranh
nhau và chỉ một bên nhận từng thông điệp.

Để mọi dịch vụ cùng nhận cùng một sự kiện, dùng một fanout exchange trong
Bài 7: khi `SubmissionGraded` xảy ra, fanout ghi bản sao vào queue riêng của
Grading/notification/audit thay vì để các service cùng nghe một work queue.

## 8. Bảng phá thử

| # | Thao tác | Dự đoán | Kết quả/giải thích |
|---:|---|---|---|
| 1 | POST thiếu `answerText` | 400 | API kiểm tra đầu vào, không tạo submission hay publish. |
| 2 | POST JSON hỏng `{ abc` | 400 | Model binding từ chối body JSON không hợp lệ. |
| 3 | Tắt RabbitMQ rồi POST | 500/không gửi được | API phụ thuộc broker; broker là thành phần phải vận hành. |
| 4 | Tắt worker rồi POST 3 bài | 202, Ready=3 | Worker tắt; thông điệp durable/persistent nằm trong queue. |
| 5 | Tắt worker khi đang chấm trước ACK | Ready tăng, Unacked giảm | RabbitMQ giao lại thông điệp. |
| 6 | Notification worker consume chung queue | Chia mất 3/4 bài | Competing consumer, không phải broadcast. |

Đã bổ sung project `src/Notification.Worker`. Khi chạy cùng hàng đợi với
`Grading.Worker`, hai consumer cạnh tranh; Notification.Worker không nhận mọi
bài. Kết quả chạy thật với 4 bài: Notification nhận 1001, 1003, 1004; W2 nhận
1002. Chỉ một trong hai consumer nhận mỗi bài. Cách đúng để broadcast là mỗi
dịch vụ khai báo queue riêng và bind vào fanout exchange.

## 9. Build và xác nhận

`dotnet build .\AsyncQueueSubmissionSystem.slnx` đã thành công với
0 warning và 0 error. Docker Desktop và RabbitMQ container
`edusubmit-rabbitmq` đã được khởi động thật. Đã chạy thử API, ba worker,
worker background và Notification.Worker; kết quả queue và phân bài được ghi
ở các mục trên.
