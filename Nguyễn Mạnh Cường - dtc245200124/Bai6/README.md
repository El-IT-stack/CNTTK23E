# Bài 6: Xử lý bất đồng bộ với hàng đợi và Worker Service (RabbitMQ + EduSubmit)

## 1. Cấu trúc thư mục

- `TaskQueueDemo/`: Demo cơ bản với RabbitMQ và .NET Worker Service
  - `src/Messaging.Contracts`: Hợp đồng dùng chung (`QueueNames.TaskQueue`, `TaskMessage`)
  - `src/MessageSender`: Console Producer gửi thông điệp JSON, hỗ trợ gửi nhiều việc, ca `tam-thoi`, ca `hong` (JSON lỗi) và đối số mức ưu tiên `priority` (1–3)
  - `src/TaskProcessor`: Worker Service (`BackgroundService`) dùng `BasicQosAsync` (`prefetchCount: 1`), `autoAck: false`, xử lý 3 nhánh `ack` / `nack(requeue: true)` / `nack(requeue: false)` và thống kê số việc hoàn thành / `nack` khi dừng
- `AsyncQueueSubmissionSystem/`: Hệ thống EduSubmit chấm bài bất đồng bộ
  - `src/EduSubmit.Contracts`: `MessagingNames.GradingQueue` (`edusubmit.grading.jobs`) và 4 record hợp đồng (`SubmitAssignmentRequest`, `GradingJobMessage`, `SubmissionAcceptedResponse`, `SubmissionStatusResponse`), đã bổ sung `Priority` mặc định `= 1` ở cuối record (BT1)
  - `src/Submission.Api`: Web API cổng `5000`, kiểm tra đầu vào (`studentId`, `answerText`, `priority` từ `1..3`), cấp `submissionId`, đẩy job vào RabbitMQ và trả `202 Accepted`
  - `src/Grading.Worker`: Console consumer đọc `edusubmit.grading.jobs`, giả lập chấm bài 2 giây, in điểm + `priority` rồi mới `BasicAckAsync`
- `requests.http` (tại gốc `Bai6/` và trong `AsyncQueueSubmissionSystem/`): Tập các ca kiểm thử REST Client

---

## 2. Hướng dẫn chạy

### Bước 1: Bật RabbitMQ bằng Docker
```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```
Trang quản trị RabbitMQ Management: `http://localhost:15672` (tài khoản `guest` / `guest`).

### Bước 2: Chạy `TaskQueueDemo`
```powershell
# Cửa sổ Worker 1
dotnet run --project TaskQueueDemo/src/TaskProcessor

# Cửa sổ Worker 2 (tùy chọn)
dotnet run --project TaskQueueDemo/src/TaskProcessor -- --Worker:Name=W2

# Cửa sổ Sender
dotnet run --project TaskQueueDemo/src/MessageSender -- 5
dotnet run --project TaskQueueDemo/src/MessageSender -- 3 gap 3
dotnet run --project TaskQueueDemo/src/MessageSender -- 1 tam-thoi
dotnet run --project TaskQueueDemo/src/MessageSender -- hong
```

### Bước 3: Chạy `AsyncQueueSubmissionSystem` (3 cửa sổ)
```powershell
# Cửa sổ 2: API (cổng 5000)
dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api

# Cửa sổ 3: Worker
$env:WORKER_NAME="W1"
dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
```
Gửi yêu cầu bằng `requests.http` (REST Client) tới `http://localhost:5000`.

---

## 3. Giải thích kiến trúc

### 3.1. Vì sao `POST /api/submissions` trả `202 Accepted` thay vì `200 OK`?
- Việc chấm bài tự động (biên dịch, chạy test) mất nhiều thời gian (2 giây đến vài phút). Nếu gọi đồng bộ và chờ kết quả ngay trong HTTP request (`200 OK`), người dùng bị treo kết nối, dễ gặp lỗi timeout khi nhiều sinh viên nộp bài sát hạn chót, và nếu dịch vụ chấm tắt thì toàn bộ lượt nộp bài bị lỗi `503`.
- Trả về **`202 Accepted`** nghĩa là: `Submission.Api` đã **tiếp nhận** bài nộp, cấp `submissionId`, lưu trạng thái `"Processing"` và đẩy việc vào hàng đợi RabbitMQ; việc chấm bài được tách ra chạy bất đồng bộ ở tiến trình nền (`Grading.Worker`). Phản hồi kèm header `Location` và trường `statusUrl` (`/api/submissions/{submissionId}`) để máy khách hỏi lại trạng thái sau.

### 3.2. Sơ đồ luồng 5 bước
```text
[1. Sinh viên / Client]
        |  POST /api/submissions (JSON)
        v
[2. Submission.Api (Producer, :5000)]
        |  (a) Cấp submissionId, lưu status="Processing"
        |  (b) Trả ngay HTTP 202 Accepted + statusUrl (~10 ms)
        |  (c) BasicPublishAsync(exchange="", routingKey="edusubmit.grading.jobs", Persistent=true)
        v
[3. RabbitMQ Broker (:5672)]
        |  Queue: edusubmit.grading.jobs (durable=true)
        |  (4) Deliver thông điệp cho 1 worker rảnh (autoAck=false, prefetch=1)
        v
[4-5. Grading.Worker (Consumer)]
        |  Chấm bài (2 giây) -> in "Da cham submission ..." -> BasicAckAsync
        v
[RabbitMQ xóa thông điệp khỏi hàng đợi]
```

### 3.3. Ý nghĩa `Ready` / `Unacked` và thí nghiệm tắt/bật Worker (BT3)
- **`Ready`**: Số thông điệp đang nằm chờ trong hàng đợi, chưa có consumer nào nhận. Khi tắt `Grading.Worker` rồi gửi 3 bài nộp, `Submission.Api` vẫn trả `202 Accepted` bình thường; trên tab *Queues* của trang `15672` (hoặc `rabbitmqctl list_queues`), hàng đợi `edusubmit.grading.jobs` hiển thị `Ready = 3, Unacked = 0`. Khi bật lại `Grading.Worker`, cả 3 bài tồn đọng được lấy ra chấm lần lượt, không bài nào bị mất (*temporal decoupling*).
- **`Unacked`**: Số thông điệp broker đã giao (`deliver`) cho worker nhưng chưa nhận được `BasicAckAsync`. Nếu một worker (`W1`) đang cầm bài (`Ready = 0, Unacked = 1`) rồi bị tắt ngang (Ctrl+C / kill) trước khi kịp `ack`, kênh TCP đóng lại nên RabbitMQ tự động chuyển thông điệp đó từ `Unacked` quay về `Ready` (`Ready = 1, Unacked = 0`) và giao lại cho worker khác (`W2`, hoặc chính `W1` khi bật lại) với cờ `Redelivered = true` (`GIAO LAI`).

---

## 4. Kết quả bài tập BT2 & BT4

### 4.1. BT2: Chạy 3 `Grading.Worker` cùng lúc và gửi 10 bài
Khi khởi động 3 cửa sổ worker (`W1`, `W2`, `W3`) cùng lắng nghe hàng đợi `edusubmit.grading.jobs` với `BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false)` và gửi 10 bài nộp (`1001` → `1010`):

| Worker | Các bài được chấm (kết quả chạy thực tế) | Số bài |
| --- | --- | --- |
| `W1` | `1001`, `1004`, `1007`, `1010` | 4 |
| `W2` | `1002`, `1005`, `1008` | 3 |
| `W3` | `1003`, `1006`, `1009` | 3 |
| **Tổng** | **Không bài nào bị trùng lặp** | **10** |

**Giải thích**: Đây là mô hình **competing consumers** (các bên tiêu thụ cạnh tranh). RabbitMQ chỉ giao **mỗi thông điệp cho đúng một worker**. Nhờ đặt `prefetchCount = 1`, mỗi worker chỉ giữ tối đa 1 thông điệp chưa `ack` tại một thời điểm; worker nào chấm xong và gửi `BasicAckAsync` trước sẽ nhận bài tiếp theo, giúp 10 bài (mỗi bài 2 giây) hoàn thành trong khoảng ~8 giây thay vì ~20 giây, và có thể mở rộng thêm worker mà không cần sửa code `Submission.Api`. *(Lưu ý: thứ tự chia cụ thể giữa `W1`/`W2`/`W3` ở mỗi lần chạy có thể khác nhau tùy tốc độ sẵn sàng của từng tiến trình.)*

### 4.2. BT4: `Notification.Worker` nghe cùng hàng đợi `edusubmit.grading.jobs`
- **Hiện tượng**: Nếu `Notification.Worker` và `Grading.Worker` cùng đăng ký `BasicConsumeAsync` trên **cùng một hàng đợi** `edusubmit.grading.jobs`, cả hai **KHÔNG** cùng nhận được mọi thông điệp. Thay vào đó, RabbitMQ phân phối thông điệp theo kiểu *competing consumers* (chia đều giữa các consumer của queue đó). Những bài rơi vào `Notification.Worker` sẽ bị lấy mất khỏi queue mà không được `Grading.Worker` chấm, dẫn đến các bài này kẹt mãi ở trạng thái `"Processing"`.
- **Đề xuất cách sửa (dùng `fanout` exchange)**:
  - Thay vì cho nhiều dịch vụ khác chức năng nghe chung một queue, chuyển sang mô hình Publish/Subscribe với **`fanout` exchange** (hoàn thiện ở Bài 7).
  - Cụ thể: khi `Grading.Worker` chấm xong, nó phát sự kiện `SubmissionGraded` lên một `fanout` exchange (ví dụ `edusubmit.events`). Mỗi dịch vụ quan tâm tự tạo **hàng đợi riêng** (ví dụ `edusubmit.notifications` cho `Notification.Worker` và `edusubmit.audit` cho dịch vụ ghi nhật ký) và **bind** vào `fanout` exchange đó. Khi có sự kiện, `fanout` exchange sao chép thông điệp tới **tất cả** hàng đợi đã bind, đảm bảo cả hai dịch vụ đều nhận đủ thông điệp mà không tranh giành nhau.

---

## 5. Bảng Phá thử

| Thao tác | Dự đoán | Kết quả quan sát | Giải thích |
| --- | --- | --- | --- |
| `POST /api/submissions` **thiếu `answerText`** | Trước BT1: API vẫn nhận và trả `202`, đẩy thông điệp rỗng vào queue; sau BT1: API chặn và trả `400` | Trước BT1: trả `202`, worker xử lý sai hoặc lỗi/kẹt `Unacked`; sau BT1 (đã thêm validate): API trả `400 Bad Request` (`"studentId va answerText la bat buoc."`), không đưa vào hàng đợi | Kiểm tra đầu vào tại cửa vào API giúp loại bỏ dữ liệu rỗng trước khi publish vào RabbitMQ |
| `POST /api/submissions` với **JSON hỏng** (`{ abc`) | ASP.NET Core từ chối giải mã JSON và trả `400` | Trả `400 Bad Request`, không tạo `submissionId`, không có thông điệp vào hàng đợi | Minimal API model binding từ chối body JSON không hợp lệ trước khi vào handler |
| **Tắt RabbitMQ** rồi gửi `POST /api/submissions` | API không kết nối được tới cổng `5672` nên báo lỗi `500` | Trả `500 Internal Server Error` với ngoại lệ `BrokerUnreachableException` | Hàng đợi tách rời API với worker nhưng bản thân API vẫn phụ thuộc vào broker RabbitMQ |
| Đặt **`autoAck: true`** rồi tắt worker giữa chừng khi đang chấm | Thông điệp đã bị xóa ngay khi giao nên bị mất khi worker tắt | Khi kill worker lúc đang `Task.Delay`, số thông điệp còn lại giảm nhưng bài đang chấm không quay lại queue (mất bài) | Với `autoAck: true`, broker xóa thông điệp ngay lúc `deliver` mà không chờ worker xử lý xong |
| **Đổi tên `GradingQueue`** ở worker sang tên khác | Worker không nhận được bài từ API | Worker chạy bình thường không báo lỗi nhưng chờ mãi; trang `15672` xuất hiện 2 hàng đợi khác nhau | `QueueDeclareAsync` tự tạo queue mới nếu chưa tồn tại; hai bên gõ khác tên queue sẽ nói chuyện ở hai hàng đợi riêng |
| **`Notification.Worker` nghe chung queue** với `Grading.Worker` | Hai bên chia nhau thông điệp, bài rơi vào `Notification.Worker` không được chấm | `Notification.Worker` lấy mất một phần thông điệp; các bài đó không có log `"Da cham"` và kẹt trạng thái `"Processing"` | Một queue + nhiều consumer mặc định là *competing consumers* (chia việc), không phải broadcast |
