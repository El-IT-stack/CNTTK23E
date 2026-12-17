# AsyncQueueSubmissionSystem

Phần 3: API xác thực yêu cầu, đưa job bền vững vào RabbitMQ và trả `202 Accepted`; console worker chấm bài ở nền. Solution dùng .NET 10 và `RabbitMQ.Client` 7.2.2.

## Cấu trúc

- `src/EduSubmit.Contracts`: tên queue và hợp đồng request/message/response dùng chung.
- `src/Submission.Api`: Minimal API tại `http://localhost:5000`.
- `src/Grading.Worker`: consumer console, không mở HTTP port.
- `requests.http`: các ví dụ kiểm tra API và BT1.

## Cấu hình RabbitMQ

Mặc định API và worker kết nối `HostName=localhost`, `Port=5673`, user/password `guest`. Các giá trị nằm trong `appsettings.json` riêng của từng project; có thể override bằng biến môi trường .NET, ví dụ:

```powershell
$env:RabbitMq__HostName = "localhost"
$env:RabbitMq__Port = "5673"
$env:RabbitMq__UserName = "guest"
$env:RabbitMq__Password = "guest"
```

Broker của bài trước là container `edusubmit-rabbitmq`, AMQP `localhost:5673`, trang quản trị `http://localhost:15673`. Container có thể đã chạy. Kiểm tra an toàn trước:

```powershell
docker ps --filter "name=^/edusubmit-rabbitmq$" --format "table {{.Names}}`t{{.Status}}`t{{.Ports}}"
Test-NetConnection localhost -Port 5673
```

Chỉ khi container đúng tên đang dừng mới khởi động riêng container đó:

```powershell
docker start edusubmit-rabbitmq
```

Không tạo broker mới bằng cổng 5672 và không dừng/xóa container khác.

## Build và chạy: ba cửa sổ PowerShell

Mở mỗi cửa sổ tại thư mục `AsyncQueueSubmissionSystem`:

```powershell
Set-Location "D:\Code_demo\Bai1\CNTTK23E\Giàng Minh Vũ - dtc245200014\Bai6\AsyncQueueSubmissionSystem"
```

Build solution:

```powershell
dotnet build .\AsyncQueueSubmissionSystem.slnx
```

### Cửa sổ 1: RabbitMQ

Xác nhận container và cổng như mục trên. Nếu cần mở trang quản trị, truy cập `http://localhost:15673` và đăng nhập bằng thông tin broker hiện có. Mở **Queues and Streams** rồi quan sát `edusubmit.grading.jobs`: `Ready` là số message đang chờ; `Unacked` là số message worker đã nhận nhưng chưa ACK.

### Cửa sổ 2: API

```powershell
Set-Location "D:\Code_demo\Bai1\CNTTK23E\Giàng Minh Vũ - dtc245200014\Bai6\AsyncQueueSubmissionSystem"
dotnet run --project .\src\Submission.Api
```

API lắng nghe `http://localhost:5000`. `GET /` trả health đơn giản. Dùng REST Client mở `requests.http`, hoặc gửi JSON từ PowerShell:

```powershell
$body = @{ assignmentId = 101; studentId = "student-001"; answerText = "A sufficiently detailed answer for the grading worker demonstration." } | ConvertTo-Json
$accepted = Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body $body
$accepted
Invoke-RestMethod "http://localhost:5000$($accepted.statusUrl)"
```

Yêu cầu hợp lệ nhận HTTP 202, `status=Processing`, `submissionId` và `statusUrl`. 202 xác nhận API đã xếp việc thành công, chưa phải điểm chấm. Lỗi JSON/validation trả 400; lỗi publish do broker trả 500 và không giả vờ nhận bài.

### Cửa sổ 3: worker

```powershell
Set-Location "D:\Code_demo\Bai1\CNTTK23E\Giàng Minh Vũ - dtc245200014\Bai6\AsyncQueueSubmissionSystem"
dotnet run --project .\src\Grading.Worker
```

Worker mặc định tên `W1`, đợi 2 giây để giả lập chấm. Dừng bằng `Ctrl+C`. Đổi tên worker hoặc thời gian chấm để thử:

```powershell
$env:WORKER_NAME = "W2"
$env:GRADING_DELAY_SECONDS = "5"
dotnet run --project .\src\Grading.Worker
```

Khởi chạy worker thứ ba trong cửa sổ riêng với `WORKER_NAME=W3`. Priority 3 dùng delay 1 giây như BT1; các mức khác dùng `GRADING_DELAY_SECONDS`. Điểm giả lập theo độ dài answer: từ 80 ký tự là 10, từ 40 là 8, từ 12 là 6, ngắn hơn là 3. Worker in kết quả; luồng một chiều cơ bản không cập nhật trạng thái API, vì vậy status vẫn `Processing`.

## Luồng và bảo đảm

1. Client POST nội dung bài.
2. API xác thực, cấp submission ID và lưu `Processing`.
3. API publish JSON UTF-8 tới default exchange, routing key `edusubmit.grading.jobs`; queue durable và message persistent.
4. API chỉ trả 202 sau khi publish hoàn tất.
5. Worker nhận thủ công (`autoAck=false`), chấm rồi ACK. JSON message hỏng bị reject không requeue.

Publisher mở connection/channel cho từng lần publish để giữ ví dụ ngắn và vòng đời rõ ràng theo bài tập. Khi tải thực tế, nên tái sử dụng connection lâu dài; channel không nên được dùng đồng thời tùy tiện. Message không được ACK trước khi chấm xong. RabbitMQ có thể giao lại message chưa ACK khi worker mất kết nối, nên bảo đảm là at-least-once và việc chấm có thể lặp, không phải exactly-once.

`SubmissionStore` dùng dictionary trong RAM. Khởi động lại API làm mất status map và ID bắt đầu lại; queue durable/persistent không thay thế database lưu submission. Bài 5 gRPC đợi lời gọi đồng bộ; Bài 6 tách công việc qua queue và trả kết quả tiếp nhận trước khi chấm xong.

## BT1–BT4 và thí nghiệm

### BT1: priority

`Priority` nằm cuối hai record, mặc định 1 để client cũ tiếp tục gửi được. API nhận 1–3, ngoài khoảng trả 400. Worker in priority; priority hiện chỉ để minh họa/điều chỉnh delay, **không phải queue ưu tiên RabbitMQ** vì queue không khai báo `x-max-priority`. `requests.http` có mẫu priority 3 và 9.

### BT2: ba worker, mười bài

Gửi mười request mẫu `bt2-01` tới `bt2-10` trong `requests.http` khi W1/W2/W3 đang chạy. Ghi lại worker và ID từ log `Da cham`; phân tải phụ thuộc thời gian nhận và xử lý, không được đảm bảo chia đều. Bảng dưới là chỗ điền quan sát thực tế:

| Worker | Submission IDs thực sự đã chấm | Số bài |
|---|---|---:|
| W1 | 3, 6, 9, 12 | 4 |
| W2 | 4, 7, 10 | 3 |
| W3 | 5, 8, 11 | 3 |
| **Tổng** | **3–12 (10 bài)** | **10** |

Đã chạy ba worker đồng thời; cả 10 POST trả 202. Log từng worker ghi `Da cham`; sau khi hoàn tất RabbitMQ báo `Ready=0`, `Unacked=0`, ba consumer. Kết quả là 4/3/3 trong lần chạy này, không phải cam kết chia đều.

### BT3: worker dừng trước ACK

Đã thử an toàn trên queue `edusubmit.grading.jobs`: worker `BT3-W1` delay 20 giây nhận submission 13; RabbitMQ quan sát `Ready=0, Unacked=1`. Dừng worker trong lúc chấm; sau khi kết nối đóng, RabbitMQ chuyển message về `Ready=1, Unacked=0` (consumer=0). Worker `BT3-W2` nhận lại, chấm và ACK; queue về `Ready=0, Unacked=0`. Đây là bằng chứng giao lại thực tế; nếu xử lý đã hoàn tất trước khi mất ACK thì có thể bị chấm lặp.

### BT4: nhiều subscriber

Nhiều consumer trên cùng một queue là competing consumers: mỗi message được giao cho một consumer. Nếu `Notification.Worker` cùng nghe queue grading, nó có thể lấy job và ACK mà không chấm; submission tương ứng sẽ không có kết quả và vẫn `Processing`. Hướng mở rộng là fanout exchange với queue riêng cho từng subscriber (Bài 7); phần này không triển khai.

### Phá thử

| Thao tác | Dự đoán | Kết quả quan sát | Giải thích |
|---|---|---|---|
| Bỏ `answerText` hoặc chỉ gửi whitespace | HTTP 400; không publish | Chưa chạy | Validation trước khi tạo/publish job |
| Gửi JSON hỏng `{ abc` | HTTP 400; không publish | Chưa chạy | Minimal API từ chối body không deserialize được |
| Dừng broker rồi POST hợp lệ | HTTP 500; không trả 202 | Chưa chạy | Publisher không kết nối/publish được |
| Pause broker đang chạy | Client có thể timeout/lỗi; không có 202 giả | Chưa chạy; không pause container | Chỉ thử trên đúng `edusubmit-rabbitmq` và unpause ngay; cần kiểm soát timeout |
| Worker nghe nhầm queue | Worker không nhận job ở queue chuẩn; Ready tăng | Chưa chạy | Routing key/queue phải trùng hằng contract |
| Đổi tên queue ở một phía | API hoặc worker lỗi khai báo/kết nối tùy trạng thái queue | Chưa chạy | Hai phía phải dùng cùng queue durable và tên |

Không xóa queue để thử. Chỉ thao tác trên `edusubmit.grading.jobs` nếu cần thí nghiệm.

### Báo kết quả ngược về API hay phát event

| Cách | Ưu điểm | Đánh đổi |
|---|---|---|
| Worker gọi API (ví dụ PUT status/score) | Dễ hiểu, API làm nguồn trạng thái | Worker phụ thuộc trực tiếp API; cần xử lý retry/idempotency |
| Phát `SubmissionGraded` event | Nhiều subscriber có thể phản ứng độc lập | Cần exchange/queue riêng và xử lý event; thuộc hướng Bài 7 |

Slide mở rộng Bài 6 có thể bổ sung PUT API; luồng cơ bản ở đây chỉ giữ `Processing` và in điểm tại worker.

## Trạng thái xác minh của lần triển khai

- `dotnet build .\AsyncQueueSubmissionSystem.slnx`: thành công, 0 warning, 0 error.
- API thật: `GET /` 200; POST hợp lệ 202; status URL 200/`Processing`; ID lạ 404.
- Validation thật: thiếu answer 400, answer whitespace 400, JSON hỏng 400, priority 9 là 400, priority 3 hợp lệ 202. Các yêu cầu bị từ chối không tạo job (queue chỉ nhận hai request hợp lệ đầu tiên trước khi worker được bật).
- Broker/port thật: container `edusubmit-rabbitmq` hoạt động, AMQP host port 5673; management API đọc queue thành công bằng guest cục bộ. Trước worker, hai message đã publish cho thấy `Ready=2`, `Unacked=0`; sau worker `Ready=0`, `Unacked=0`.
- BT2: ba worker và mười job thực chạy; phân công/log và Ready/Unacked ghi ở trên.
- BT3: chạy thực, quan sát `Unacked=1` → `Ready=1, Unacked=0` → worker khác ACK, queue về 0/0.
- Worker tắt: ba POST trả 202; sau khi broker cập nhật thống kê, queue có `Ready=3`, `Unacked=0`, `consumers=0`. Bật worker lại đã xử lý ba submission và đưa queue về `Ready=0`, `Unacked=0`.
- Chưa thử broker dừng, broker pause/timeout, worker nghe queue sai hoặc cố ý đổi tên queue. Không pause/dừng broker và không tác động container khác.
- Trang quản trị web trả 401 nếu không gửi đăng nhập; trạng thái queue đã được xác minh qua Management HTTP API bằng tài khoản guest cục bộ.

Xem `requests.http` để chạy lại các ca API. Kết quả chấm không được ghi lại trong API: worker chỉ in điểm theo luồng cơ bản.
