# Bài 6: Xử lý bất đồng bộ với hàng đợi và Worker Service (RabbitMQ + EduSubmit)

**Sinh viên:** Giàng Hồng Anh — **MSSV:** `dtc245200156` — **Lớp:** CNTT K23E

## 1. Cấu trúc thư mục

- `TaskQueueDemo/`: Solution thực hành phần 2 (`Messaging.Contracts`, `MessageSender`, `TaskProcessor`).
- `AsyncQueueSubmissionSystem/`: Solution áp dụng cho EduSubmit (`EduSubmit.Contracts`, `Submission.Api`, `Grading.Worker`, `Notification.Worker`) và `requests.http` (9 ca kiểm thử).
- `anh/`: Ảnh chụp minh chứng toàn cửa sổ (hiển thị đường dẫn thư mục chứa MSSV `dtc245200156` và mã commit `git rev-parse --short HEAD`), gồm:
  - Ảnh chạy đúng: `CD1.png`, `CD2.png`.
  - Ảnh 4 ca phá thử: `PT1.png`, `PT2.png`, `PT3a.png`, `PT3b.png`, `PT4a.png`, `PT4b.png`.

## 2. Hướng dẫn build và chạy nhanh (3 cửa sổ)

### Bước chuẩn bị — RabbitMQ (Docker)
```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```
Trang quản trị RabbitMQ: `http://localhost:15672` (`guest` / `guest`).

### Solution 1: `TaskQueueDemo` (`MessageSender` và `TaskProcessor`)
```powershell
cd "Giàng Hồng Anh - dtc245200156/Bai6/TaskQueueDemo"
dotnet build

# Cửa sổ 1: gửi 5 công việc vào demo.task.queue (khi chưa bật worker)
dotnet run --project src/MessageSender -- 5

# Cửa sổ 2: chạy TaskProcessor xử lý hàng đợi
dotnet run --project src/TaskProcessor
```

### Solution 2: `AsyncQueueSubmissionSystem` (`Submission.Api` cổng `5000` và `Grading.Worker`)
```powershell
cd "Giàng Hồng Anh - dtc245200156/Bai6/AsyncQueueSubmissionSystem"
dotnet build

# Cửa sổ 1: chạy API nộp bài (REST/JSON, cổng 5000)
dotnet run --project src/Submission.Api --urls http://localhost:5000

# Cửa sổ 2: chạy dịch vụ chấm bài (Worker Service, không mở cổng HTTP)
dotnet run --project src/Grading.Worker
```

---

## 3. Giải thích kiến trúc (3 câu hỏi trọng tâm)

### Câu 1: Vì sao `POST /api/submissions` trả `202 Accepted` thay vì `200 OK`?
- Chấm bài là tác vụ tốn thời gian (biên dịch, chạy test mất nhiều giây đến vài phút). Nếu giữ kết nối HTTP chờ chấm xong mới trả `200 OK` (đồng bộ), người dùng phải chờ lâu, dễ bị timeout khi hệ thống quá tải hoặc làm hỏng luôn thao tác nộp bài khi dịch vụ chấm đang tắt/bảo trì.
- Với hàng đợi, `Submission.Api` tách việc **nhận bài (nhanh)** khỏi **chấm bài (chậm)**: chỉ cần cấp `submissionId`, lưu trạng thái `"Processing"`, đẩy `GradingJobMessage` vào RabbitMQ rồi trả ngay **`202 Accepted`** kèm header `Location` và `statusUrl` (`/api/submissions/{id}`) để máy khách tra cứu trạng thái sau.

### Câu 2: Luồng xử lý 5 bước trong EduSubmit

```text
Sinh viên (Client)
   |
   | (1) POST /api/submissions
   v
Submission.Api (Producer, :5000)
   |--- (2) Trả ngay 202 Accepted + submissionId + statusUrl (/api/submissions/{id})
   |
   | (3) Đóng gói GradingJobMessage (JSON, Persistent=true) -> BasicPublishAsync
   v
RabbitMQ (Broker :5672, queue: edusubmit.grading.jobs, durable=true)
   |
   | (4) BasicConsumeAsync (autoAck=false, prefetchCount=1) -> deliver cho 1 worker rảnh
   v
Grading.Worker (Consumer, không mở cổng)
   |--- (5) Chấm bài -> in "Da cham..." -> gửi BasicAckAsync -> broker xóa thông điệp
```

- **Điểm hẹn duy nhất** giữa `Submission.Api` và `Grading.Worker` là tên hàng đợi (`MessagingNames.GradingQueue = "edusubmit.grading.jobs"`) và hợp đồng thông điệp trong `EduSubmit.Contracts`.

### Câu 3: Ý nghĩa `Ready` và `Unacked` trên trang quản trị `http://localhost:15672`
- **`Ready`**: Số thông điệp đang nằm sẵn trong hàng đợi chờ được giao cho worker (ví dụ khi tắt worker hoặc tốc độ nộp bài nhanh hơn tốc độ chấm).
- **`Unacked`**: Số thông điệp đã được broker giao cho worker xử lý nhưng **chưa nhận được `BasicAckAsync`**. Nếu worker sập hoặc tắt đột ngột trước khi gửi `ack`, RabbitMQ sẽ tự chuyển thông điệp từ `Unacked` quay về `Ready` để giao lại (`Redelivered = true`) cho worker khác.

---

## 4. Kết quả chạy đúng

### Ảnh `CD1`: Terminal chạy `Submission.Api` và `Grading.Worker`
![CD1](anh/CD1.png)

### Ảnh `CD2`: Trang quản trị RabbitMQ `http://localhost:15672` tab Queues (`Ready` / `Unacked`)
![CD2](anh/CD2.png)

---

## 5. Bảng Phá thử (Dự đoán trước, chạy đối chiếu)

| Ca | Thao tác phá thử | Dự đoán trước khi chạy | Kết quả thật | Giải thích | Ảnh |
| :---: | --- | --- | --- | --- | --- |
| **PT1** | Gửi `POST /api/submissions` thiếu `answerText` | Bản cơ bản (trước BT1) chưa kiểm tra đầu vào nên API vẫn trả `202 Accepted`; khi worker xử lý `AnswerText` bị thiếu/null sẽ phát sinh lỗi trước lúc `ack`, giữ thông điệp ở trạng thái `Unacked = 1`. (Sau khi thêm BT1 ở commit tiếp theo, API chặn với `400 Bad Request`.) | Ở commit cơ bản: API trả `202 Accepted`, `Grading.Worker` báo lỗi khi đọc `answerText` rỗng/null, RabbitMQ giữ **`Unacked = 1`**. Sau BT1 (`requests.http` ca #7): API trả `400 Bad Request`. | Nếu thiếu kiểm tra đầu vào ở API và thiếu `BasicNack(requeue: false)` ở worker, thông điệp lỗi sẽ kẹt `Unacked` (hoặc lặp vô hạn nếu requeue). | ![PT1](anh/PT1.png) |
| **PT2** | Tắt RabbitMQ container rồi gửi `POST /api/submissions` | API không kết nối được tới broker ở cổng `5672` nên không đẩy được job vào hàng đợi và văng lỗi `500`. | API ném `RabbitMQ.Client.Exceptions.BrokerUnreachableException` và trả về HTTP **`500 Internal Server Error`**. | Dù đã tách rời `Submission.Api` và `Grading.Worker`, cả hai dịch vụ đều phụ thuộc vào khả năng sẵn sàng của RabbitMQ broker. | ![PT2](anh/PT2.png) |
| **PT3** | Tắt `Grading.Worker` (`W1`) giữa lúc đang chấm (`Unacked = 1`), sau đó bật worker khác (`W2`) | Do `W1` bị dừng trước khi gửi `BasicAckAsync`, RabbitMQ thu hồi thông điệp từ `Unacked = 1` chuyển về `Ready = 1`; khi `W2` kết nối, `W2` nhận lại job kèm cờ `Redelivered = true` (`GIAO LAI`). | Ban đầu `Unacked = 1`; sau khi tắt `W1`, hàng đợi chuyển sang **`Ready = 1, Unacked = 0`**; khi bật `W2`, terminal in **`GIAO LAI`** và chấm xong (`BasicAckAsync`). | Cơ chế `autoAck: false` + `BasicAckAsync` sau khi làm xong đảm bảo không mất bài nộp khi một worker gặp sự cố giữa chừng. | ![PT3a](anh/PT3a.png) ![PT3b](anh/PT3b.png) |
| **PT4** | Tắt hết `Grading.Worker`, nộp 3 bài liên tiếp qua `POST /api/submissions`, sau đó bật lại worker | 3 bài nộp vẫn được API tiếp nhận `202 Accepted` và xếp hàng chờ trong RabbitMQ (`Ready = 3`); khi bật lại worker, cả 3 bài lần lượt được lấy ra chấm và `Ready` giảm về `0`. | Trước khi bật worker: API trả `202 Accepted` cho cả 3 bài, tab Queues hiển thị **`Ready = 3, Unacked = 0`**; sau khi bật worker, cả 3 bài được chấm xong và **`Ready` về `0`**. | RabbitMQ đóng vai trò bộ đệm bền vững (`durable: true`, `Persistent: true`), giữ an toàn bài nộp ngay cả khi worker đang ngoại tuyến. | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |

---

## 6. Kết quả bài tập nâng cao (BT1–BT4)

### BT1: Thêm `Priority` (1–3) và kiểm tra đầu vào ở `Submission.Api`
- Thêm `int Priority = 1` vào cuối `SubmitAssignmentRequest` và `GradingJobMessage` trong `EduSubmit.Contracts/Messages.cs`.
- Trong `Submission.Api/Program.cs`:
  - Thiếu `studentId` hoặc `answerText` → `400 Bad Request` (`{"error":"studentId va answerText la bat buoc."}`).
  - `priority` ngoài khoảng `1..3` (ví dụ `priority = 9`) → `400 Bad Request` (`{"error":"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."}`).
- Đã kiểm thử đầy đủ trong `AsyncQueueSubmissionSystem/requests.http` (9 ca đều có dòng `# Mong đợi: ...`).

### BT2: Chạy 3 `Grading.Worker` song song (Competing Consumers)
- Khi chạy 3 tiến trình `Grading.Worker` (`W1`, `W2`, `W3`) cùng lắng nghe hàng đợi `edusubmit.grading.jobs` với `BasicQosAsync(prefetchCount: 1)` và `autoAck: false`, RabbitMQ phân phối từng bài nộp cho 1 worker rảnh theo mô hình **competing consumers**, không bài nào bị chấm trùng.

### BT3: Xử lý mất kết nối / tắt worker trước khi `ack`
- Kết hợp với ca phá thử **PT3**: khi worker bị tắt đột ngột trong lúc đang chấm (`GRADING_DELAY_SECONDS=25`), thông điệp chưa `BasicAckAsync` sẽ tự động quay về `Ready` và được giao lại (`GIAO LAI`) cho worker mới.

### BT4: `Notification.Worker` và hướng tách sự kiện bằng Fanout Exchange
- Khi `Notification.Worker` lắng nghe cùng queue `edusubmit.grading.jobs`, nó cạnh tranh lấy mất thông điệp của `Grading.Worker` (vì một queue chỉ giao mỗi thông điệp cho đúng 1 consumer).
- **Cách sửa đúng kiến trúc:** `Grading.Worker` chấm xong phát sự kiện `SubmissionGraded` vào một **Fanout Exchange** (`edusubmit.events`); mỗi dịch vụ (`Notification.Worker`, dịch vụ log...) dùng một hàng đợi riêng bind vào exchange đó để đều nhận đủ mọi sự kiện.
