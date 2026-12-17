# Bài 6: Xử lý bất đồng bộ với hàng đợi và Worker Service (RabbitMQ + EduSubmit)

## 1. Cấu trúc thư mục

- `TaskQueueDemo/`: Solution thực hành phần 2 (`Messaging.Contracts`, `MessageSender`, `TaskProcessor`).
- `AsyncQueueSubmissionSystem/`: Solution áp dụng cho EduSubmit (`EduSubmit.Contracts`, `Submission.Api`, `Grading.Worker`, `Notification.Worker`) và `requests.http`.
- `images/`: Ảnh chụp màn hình RabbitMQ Management (`http://localhost:15672`) của các thí nghiệm và bài tập.

## 2. Hướng dẫn chạy nhanh (3 cửa sổ)

1. **Cửa sổ 1 — RabbitMQ (Docker)**:
   ```powershell
   docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
   ```
   Trang quản trị: `http://localhost:15672` (`guest` / `guest`).

2. **Cửa sổ 2 — Submission.Api (cổng 5000)**:
   ```powershell
   cd AsyncQueueSubmissionSystem
   dotnet run --project src/Submission.Api
   ```

3. **Cửa sổ 3 — Grading.Worker**:
   ```powershell
   cd AsyncQueueSubmissionSystem
   dotnet run --project src/Grading.Worker
   ```

---

## 3. Giải thích kiến trúc & các câu hỏi trọng tâm

### 3.1. Vì sao `POST /api/submissions` trả `202 Accepted` thay vì `200 OK`?
- Chấm bài là tác vụ tốn thời gian (biên dịch, chạy test mất nhiều giây đến vài phút). Nếu giữ kết nối HTTP chờ chấm xong mới trả `200 OK` (đồng bộ), người dùng phải chờ, dễ bị timeout khi quá tải hoặc hỏng cả thao tác nộp bài nếu dịch vụ chấm đang tắt.
- Với hàng đợi, `Submission.Api` tách việc **nhận bài (nhanh)** khỏi **chấm bài (chậm)**: chỉ cần cấp `submissionId`, lưu trạng thái `"Processing"`, đẩy `GradingJobMessage` vào RabbitMQ rồi trả ngay **`202 Accepted`** (~10 ms sau khi warm-up) kèm `Location` và `statusUrl` (`/api/submissions/{id}`) để máy khách hỏi lại trạng thái sau.

### 3.2. Luồng xử lý 5 bước trong EduSubmit

```text
Sinh viên (Client)
   |
   | (1) POST /api/submissions
   v
Submission.Api (Producer, :5000)
   |--- (2) Tra ngay 202 Accepted + submissionId + statusUrl (/api/submissions/{id})
   |
   | (3) Dong goi GradingJobMessage (JSON, Persistent=true) -> BasicPublishAsync
   v
RabbitMQ (Broker :5672, queue: edusubmit.grading.jobs, durable=true)
   |
   | (4) BasicConsumeAsync (autoAck=false, prefetchCount=1) -> deliver cho 1 worker ranh
   v
Grading.Worker (Consumer, khong mo cong)
   |--- (5) Cham bai (2s) -> in "Da cham..." -> gui BasicAckAsync -> broker xoa thong diep
```

- **Điểm hẹn duy nhất** giữa API và Worker là tên hàng đợi (`MessagingNames.GradingQueue = "edusubmit.grading.jobs"`) và hợp đồng thông điệp trong `EduSubmit.Contracts`.

### 3.3. Ý nghĩa `Ready` và `Unacked` trên trang quản trị 15672
- **`Ready`**: Số thông điệp đang nằm trong hàng đợi chờ được giao cho worker (ví dụ khi tắt worker hoặc gửi nhanh hơn tốc độ chấm).
- **`Unacked`**: Số thông điệp đã giao cho worker xử lý nhưng **chưa nhận được `BasicAckAsync`**. Nếu worker sập giữa chừng khi chưa ack, broker tự chuyển thông điệp đó từ `Unacked` về lại `Ready` để giao lại (`Redelivered`).

#### Minh chứng `TaskQueueDemo` (Bước 4 — gửi 5 việc khi chưa có worker)
- Lệnh: `dotnet run --project src/MessageSender -- 5`
- Hàng đợi `demo.task.queue` hiển thị `Ready = 5`, `Unacked = 0`, `Total = 5`:

![TaskQueueDemo Ready 5](images/01-taskqueue-ready-5.png)

#### Minh chứng Thí nghiệm 1 — Tắt worker, nộp 3 bài qua API
- Gửi 3 request `POST /api/submissions` khi chưa bật `Grading.Worker` → cả 3 đều trả `202 Accepted` ngay; hàng đợi `edusubmit.grading.jobs` giữ nguyên `Ready = 3`, `Unacked = 0`, `Total = 3`:

![EduSubmit Ready 3](images/02-edusubmit-ready-3.png)

---

## 4. Kết quả bài tập cuối chương (BT1–BT4)

### BT1 (Bắt buộc): Thêm `Priority` (1–3) và kiểm tra đầu vào ở API
- Đã thêm `int Priority = 1` ở cuối `SubmitAssignmentRequest` và `GradingJobMessage` trong `EduSubmit.Contracts/Messages.cs`.
- Trong `Submission.Api`:
  - Thiếu `studentId` hoặc `answerText` → `400 Bad Request` (`{"error":"studentId va answerText la bat buoc."}`).
  - `priority` ngoài `1..3` (ví dụ `priority = 9`) → `400 Bad Request` (`{"error":"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."}`).
- Đã có đủ ca test trong `AsyncQueueSubmissionSystem/requests.http` (≥ 6 ca: `GET /`, nộp hợp lệ `202`, `priority=3`, `priority=9` → `400`, hỏi trạng thái `200`, `404`, thiếu `answerText` → `400`, JSON hỏng `{ abc` → `400`, và ghi chú ca tắt RabbitMQ).
- Log worker thực tế khi nhận bài có `priority=3`:
  ```text
  [09:50:53] [W1] Nhan #1002 (priority=3), cham 2s...
  [09:50:55] [W1] Da cham submission 1002: score=8, student=SV002, priority=3 (tong 2)
  ```

### BT2: Chạy 3 `Grading.Worker` cùng lúc, gửi 10 bài (`1005` → `1014`)
- Ảnh chụp lúc 3 worker đang chấm đồng thời (`Ready = 7`, `Unacked = 3`, `Total = 10` với `prefetchCount = 1`):

![BT2 3 Workers Running](images/05-bt2-3workers-running.png)

- Bảng phân chia công việc ghi nhận từ log chạy thật (tổng 10 bài, mỗi bài đúng 1 worker chấm, không trùng):

| Worker | Các `submissionId` đã chấm | Số bài |
| --- | --- | --- |
| **W1** | `1005`, `1008`, `1011`, `1014` | 4 |
| **W2** | `1006`, `1009`, `1012` | 3 |
| **W3** | `1007`, `1010`, `1013` | 3 |
| **Tổng** | **Không bài nào trùng** | **10** |

- **Giải thích**: Ba worker cùng lắng nghe một hàng đợi `edusubmit.grading.jobs` tạo thành mô hình **competing consumers** (bên tiêu thụ cạnh tranh). RabbitMQ phân phối từng thông điệp cho đúng một worker rảnh nhờ `BasicQosAsync(prefetchCount: 1)` và `autoAck: false`, giúp mở rộng ngang độc lập mà không cần sửa `Submission.Api`.

### BT3: Tắt worker trước khi `ack`, bật lại quan sát giao lại
1. Chạy `W1` với `GRADING_DELAY_SECONDS=25`, gửi bài `#1004`. Khi `W1` đang chấm (chưa `BasicAckAsync`), hàng đợi hiển thị **`Ready = 0`, `Unacked = 1`**:

   ![BT3 Before Kill - Unacked 1](images/03-bt3-unacked-1.png)

2. Tắt cưỡng bức `W1` giữa chừng. Do kết nối TCP đóng mà chưa có `ack`, RabbitMQ trả `#1004` về hàng đợi (**`Ready = 1`, `Unacked = 0`**):

   ![BT3 After Kill - Ready 1](images/04-bt3-ready-1-after-kill.png)

3. Bật `W2`: `W2` nhận lại bài `#1004` kèm cờ `Redelivered = true` (`GIAO LAI`) và chấm xong:
   ```text
   [09:51:19] [W2] Nhan #1004 (priority=1) GIAO LAI, cham 2s...
   [09:51:21] [W2] Da cham submission 1004: score=8, student=SV777, priority=1 (tong 1)
   ```

### BT4: `Notification.Worker` nghe CÙNG hàng đợi `edusubmit.grading.jobs`
- **Kết quả chạy thật** khi bật đồng thời `Grading.Worker (W2)` và `Notification.Worker` rồi gửi 4 bài (`1015`–`1018`):
  ```text
  [W2] Da cham submission 1015: score=8, student=SV101, priority=1 (tong 1)
  [Notification] Ghi nhat ky: submission 1016 cua SV102
  [Notification] Ghi nhat ky: submission 1017 cua SV103
  [Notification] Ghi nhat ky: submission 1018 cua SV104
  ```
- **Hai dịch vụ có cùng nhận mỗi bài không?**: **Không**. Một hàng đợi chỉ giao mỗi thông điệp cho **một** consumer (chia nhau). Vì vậy `Notification.Worker` lấy mất 3/4 bài (`1016`, `1017`, `1018`) và `ack` luôn, khiến các bài này không bao giờ đến tay `Grading.Worker`.
- **Đề xuất cách sửa (Fanout Exchange)**:
  - Thay vì cho nhiều dịch vụ khác vai trò cùng nghe chung một queue công việc, `Grading.Worker` sau khi chấm xong sẽ phát sự kiện `SubmissionGraded` lên một **Fanout Exchange** (ví dụ `edusubmit.events`).
  - Mỗi dịch vụ quan tâm tạo **hàng đợi riêng** (ví dụ `edusubmit.notifications` cho `Notification.Worker` và `edusubmit.audit` cho dịch vụ ghi nhật ký) và bind vào fanout exchange đó. Khi có sự kiện, fanout exchange sẽ **sao chép** thông điệp tới mọi hàng đợi đã bind, giúp mỗi dịch vụ nhận đủ mọi sự kiện mà không tranh chấp việc chấm bài.

---

## 5. Phá thử (Dự đoán trước, chạy đối chiếu)

### 5.1. Phá thử `AsyncQueueSubmissionSystem` (EduSubmit)

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| --- | --- | --- | --- |
| **POST thiếu `answerText` (bắt buộc)** | Nếu không kiểm tra đầu vào, API vẫn nhận 202 và đẩy xuống worker làm worker lỗi; sau khi thêm validation BT1 thì API chặn ngay với 400 | Trước BT1: API trả `202` rồi worker lỗi trước khi ack; Sau BT1 (`requests.http` ca #7): API trả `400 Bad Request` (`{"error":"studentId va answerText la bat buoc."}`), không đẩy vào queue | Validation ở cửa vào `Submission.Api` ngăn dữ liệu rác lọt vào hàng đợi và tránh kẹt `Unacked` ở worker |
| **POST JSON hỏng `{ abc`** | Minimal API không parse được JSON và trả 400 ngay | API trả `400 Bad Request` (`BadHttpRequestException`), không tạo `submissionId`, không ghi vào queue | Lỗi cú pháp body bị tầng deserialization của ASP.NET Core từ chối trước khi gọi `RabbitMqPublisher` |
| **POST `priority = 9` (ngoài `1..3`)** | API từ chối với mã 400 | API trả `400 Bad Request` (`{"error":"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."}`) | Ràng buộc nghiệp vụ được kiểm tra đồng bộ ngay tại endpoint `POST /api/submissions` |
| **Tắt RabbitMQ rồi POST** | API không kết nối được broker nên báo lỗi 500 | API ném `BrokerUnreachableException` và trả `500 Internal Server Error` | Dù tách rời API và Worker, cả hai đều phụ thuộc vào độ sẵn sàng của RabbitMQ broker |
| **`Notification.Worker` nghe chung queue `edusubmit.grading.jobs`** | Hai consumer cạnh tranh nên `Notification.Worker` lấy mất một phần bài của `Grading.Worker` | `Notification.Worker` lấy 3/4 bài (`1016`–`1018`), `Grading.Worker` chỉ chấm `1015` | Một queue chia vòng tròn cho các consumer; cần tách queue + dùng `fanout` exchange cho các dịch vụ khác chức năng |

### 5.2. Phá thử `TaskQueueDemo`

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| --- | --- | --- | --- |
| **Gửi thông điệp `tam-thoi`** | Worker gặp lỗi tạm thời, `nack` với `requeue: true` để worker khác chấm lại | `W2` log `loi tam thoi -> nack, requeue=true`; `W1` nhận lại với `(GIAO LAI)` và `ack` thành công | `requeue: true` đưa thông điệp về lại hàng đợi để thử lại |
| **Gửi thông điệp JSON hỏng `hong`** | Worker không deserialize được nên bỏ qua (`requeue: false`), tránh lặp vô tận | `W2` bắt `JsonException`, log `Thong diep hong, tu choi (nack, requeue=false)` và xóa khỏi queue | Dữ liệu hỏng không thể tự đúng khi thử lại nên phải loại bỏ (`requeue: false`) |
| **Đặt `autoAck: true`, tắt worker khi đang xử lý** | Thông điệp bị mất vì broker xóa ngay lúc giao | Thông điệp bị mất khỏi hàng đợi, không worker nào chấm lại | Với `autoAck: true`, broker coi như xử lý xong ngay khi vừa đẩy đi |
| **Khai báo lại cùng tên queue với `durable: false`** | RabbitMQ báo lỗi xung đột tham số | Lỗi `406 PRECONDITION_FAILED - inequivalent arg 'durable'` | Hàng đợi đã tồn tại phải được khai báo lại với cùng thuộc tính |
