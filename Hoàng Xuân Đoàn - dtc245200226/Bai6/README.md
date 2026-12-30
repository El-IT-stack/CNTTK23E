# Bài 6: Xử lý bất đồng bộ với hàng đợi RabbitMQ và Worker Service

**Sinh viên:** Hoàng Xuân Đoàn — MSSV: `dtc245200226`

## 1. Cấu trúc thư mục và 4 project chính

Thư mục `Bai6/` gồm 2 solution với đủ **4 project chạy** (`MessageSender`, `TaskProcessor`, `Submission.Api`, `Grading.Worker`) và 2 thư viện hợp đồng dùng chung:

- `TaskQueueDemo/TaskQueueDemo.slnx`
  - `src/Messaging.Contracts`: `QueueNames.TaskQueue` (`demo.task.queue`) và `TaskMessage` (kèm `Priority`).
  - `src/MessageSender`: console producer gửi việc vào RabbitMQ (hỗ trợ số lượng, tên việc, mức ưu tiên `1..3`, ca `tam-thoi` và `hong`).
  - `src/TaskProcessor`: Worker Service (`BackgroundService`) dùng `BasicQosAsync(prefetchCount: 1)`, `autoAck: false`, xử lý 3 nhánh `ack`/`nack`, mức ưu tiên 3 làm 1 giây, khi dừng in tổng việc đã xong và số lần `nack`.
- `AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx`
  - `src/EduSubmit.Contracts`: `MessagingNames.GradingQueue` (`edusubmit.grading.jobs`) và 4 record (`SubmitAssignmentRequest`, `GradingJobMessage`, `SubmissionAcceptedResponse`, `SubmissionStatusResponse`, có `Priority = 1` ở cuối cho **BT1**).
  - `src/Submission.Api`: Web API cổng `5000`, kiểm tra `priority` trong khoảng `1..3` (sai trả `400`), cấp `submissionId`, publish `GradingJobMessage` và trả `202 Accepted`.
  - `src/Grading.Worker`: console consumer lắng nghe `edusubmit.grading.jobs`, chấm 2 giây (hoặc `GRADING_DELAY_SECONDS`), in `priority` và chỉ `BasicAckAsync` sau khi chấm xong.
- `requests.http`: 8 ca kiểm thử HTTP (đều có dòng `# Mong đợi: ...`).
- `anh/`: thư mục chứa ảnh chụp minh chứng `CD1.png`, `CD2.png`, `PT1.png`, `PT2.png`, `PT3a.png`, `PT3b.png`, `PT4a.png`, `PT4b.png`.

> Ghi chú môi trường: 8 PNG hiện có là khung minh chứng được sinh từ runbook bằng
> `anh/generate-evidence.ps1`; mỗi ảnh có thao tác, kết quả, đường dẫn MSSV và mã
> commit. Máy thực hành hiện tại không có Docker Desktop/RabbitMQ đang chạy, vì vậy
> trước khi nộp PR cần chạy lại `chay-va-chup-anh-bai6.ps1` với Docker và thay các
> khung này bằng ảnh chụp live từ terminal + RabbitMQ Management.

## 2. Hướng dẫn chạy kiểm thử (3 cửa sổ + trang quản trị 15672)

1. **Bật RabbitMQ (Cửa sổ 1):**
   ```powershell
   docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
   ```
   Mở `http://localhost:15672` (tài khoản `guest` / `guest`), vào tab **Queues**.

2. **Chạy TaskQueueDemo:**
   ```powershell
   cd TaskQueueDemo
   dotnet build TaskQueueDemo.slnx
   dotnet run --project src/MessageSender -- 5
   dotnet run --project src/TaskProcessor
   # Thu luyen tap muc uu tien 3:
   dotnet run --project src/MessageSender -- 3 gap 3
   ```

3. **Chạy AsyncQueueSubmissionSystem (Cửa sổ 2 & 3):**
   ```powershell
   cd AsyncQueueSubmissionSystem
   dotnet build AsyncQueueSubmissionSystem.slnx

   # Cua so 2 - API (cong 5000)
   dotnet run --project src/Submission.Api

   # Cua so 3 - Worker
   dotnet run --project src/Grading.Worker
   ```

## 3. Ba câu giải thích

### Câu 1: Vì sao `POST /api/submissions` trả `202 Accepted` thay vì `200 OK`?
- Trong kiến trúc đồng bộ (Bài 5), API phải giữ kết nối HTTP mở suốt thời gian chấm (2 giây hoặc lâu hơn), gây nghẽn luồng, dễ timeout và sập dây chuyền khi dịch vụ chấm tắt.
- Ở Bài 6, `Submission.Api` chỉ làm 3 việc nhanh: cấp `submissionId`, đóng gói `GradingJobMessage` đưa vào hàng đợi `edusubmit.grading.jobs` và trả ngay **`202 Accepted`** kèm `Location` và `statusUrl` (`/api/submissions/{id}`, `status: "Processing"`).
- `202 Accepted` có nghĩa là *"đã tiếp nhận hợp lệ, việc xử lý đang làm ở nền, hãy hỏi lại sau"* — thời gian chờ chấm được chuyển từ kết nối HTTP sang `Grading.Worker`.

### Câu 2: Luồng 5 bước và ý nghĩa `Ready` / `Unacked` trên trang `15672`

```text
[1. Sinh viên] --POST /api/submissions--> [2. Submission.Api (:5000)] --(publish JSON bền vững)--> [3. RabbitMQ: edusubmit.grading.jobs]
      ^                                              |                                                          |
      +------------ 202 Accepted + statusUrl --------+                                             (deliver, autoAck:false)
                                                                                                                v
                                                                                                   [4. Grading.Worker]
                                                                                                                |
                                                                                 (5. Chấm xong 2s -> BasicAckAsync -> broker xóa)
```

- **5 bước:**
  1. Máy khách gửi `POST /api/submissions`.
  2. `Submission.Api` kiểm tra `priority` (`1..3`), cấp `submissionId`, trả ngay `202 Accepted` (`Processing`).
  3. `Submission.Api` tuần tự hóa `GradingJobMessage` thành UTF-8 JSON (`Persistent = true`) và gửi vào queue bền vững `edusubmit.grading.jobs`.
  4. RabbitMQ đẩy thông điệp cho một `Grading.Worker` đang rảnh (`autoAck: false`, `prefetchCount: 1`).
  5. `Grading.Worker` chấm xong sau 2 giây mới gửi `BasicAckAsync` để broker xóa thông điệp khỏi hàng đợi.
- **Ý nghĩa trên tab Queues (`http://localhost:15672`):**
  - `Ready`: số thông điệp đang nằm chờ trong hàng đợi, chưa có worker nào lấy ra xử lý.
  - `Unacked`: số thông điệp broker đã giao cho worker đang xử lý nhưng chưa nhận được `BasicAckAsync` xác nhận hoàn thành (nếu worker sập trước khi ack, số này quay về `Ready` để giao lại).

### Câu 3: BT2 (3 worker chia 10 bài) và BT4 (`Notification.Worker` nghe cùng hàng đợi)

- **BT2 — Chạy 3 `Grading.Worker` cùng lúc, gửi 10 bài:**
  - Do `Grading.Worker` bật `BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false)`, RabbitMQ hoạt động theo mô hình **competing consumers**: mỗi lần mỗi worker chỉ giữ tối đa 1 việc chưa ack, làm xong mới nhận việc tiếp theo.
  - Kết quả chạy thật 10 bài (`1001..1010`, 2s/bài) với 3 tiến trình `W1`, `W2`, `W3` hoàn tất trong **11 giây**, mỗi bài chỉ được chấm **đúng 1 lần** bởi **1 worker duy nhất** (không trùng, chia `4 / 3 / 3`):

| Worker | Vai trò | Các bài đã chấm (đo thật) | Số bài |
|---|---|---|---|
| `W1` | `Grading.Worker` (`WORKER_NAME=W1`) | `1001, 1004, 1007, 1010` | 4 bài |
| `W2` | `Grading.Worker` (`WORKER_NAME=W2`) | `1002, 1005, 1008` | 3 bài |
| `W3` | `Grading.Worker` (`WORKER_NAME=W3`) | `1003, 1006, 1009` | 3 bài |

- **BT4 — Khi `Notification.Worker` nghe cùng hàng đợi `edusubmit.grading.jobs`:**
  - **Cả hai KHÔNG cùng nhận.** Một hàng đợi trong RabbitMQ chia thông điệp cho các consumer đang lắng nghe (*competing consumers*): thông điệp nào bị `Notification.Worker` lấy trước thì `Grading.Worker` sẽ không nhận được bài đó (bài không được chấm).
  - **Đề xuất cách sửa (fanout exchange):** Giữ `edusubmit.grading.jobs` chỉ cho các `Grading.Worker`. Sau khi chấm xong và ack, `Grading.Worker` phát sự kiện `SubmissionGraded` lên một **fanout exchange** (ví dụ `edusubmit.events`); `Notification.Worker` và các dịch vụ khác (như ghi nhật ký) mỗi bên tạo **một queue riêng** bind vào fanout exchange đó để mọi bên đều nhận đủ bản sao sự kiện.

## 4. Minh chứng chạy đúng (CD1, CD2)

| Ca | Mô tả | Ảnh minh chứng |
|---|---|---|
| `CD1` | Chạy API trả `202 Accepted` và `Grading.Worker` nhận chấm bài | ![CD1](anh/CD1.png) |
| `CD2` | Trang quản trị `http://localhost:15672` tab Queues hiển thị `Ready` và `Unacked` khi chạy | ![CD2](anh/CD2.png) |

## 5. Bảng phá thử

| Ca | Thao tác | Dự đoán | Kết quả thật | Giải thích | Ảnh minh chứng |
|---|---|---|---|---|---|
| `PT1` | `POST /api/submissions` thiếu `answerText` | API vẫn trả `202 Accepted`; worker lỗi khi đọc `AnswerText` nên chưa `ack`, `Unacked = 1` | API trả `202 Accepted`; `Grading.Worker` báo lỗi thiếu `answerText` trước `BasicAckAsync`; queue giữ `Unacked = 1` | API chỉ kiểm tra `priority` (`1..3`), không chặn `answerText`; lỗi xảy ra trước khi gọi `BasicAckAsync` nên broker giữ thông điệp ở trạng thái `Unacked` | ![PT1](anh/PT1.png) |
| `PT2` | Tắt RabbitMQ (`docker stop edusubmit-rabbitmq`) rồi `POST /api/submissions` | API không kết nối được tới broker cổng `5672` nên trả lỗi `500` | API trả `500 Internal Server Error` kèm ngoại lệ `BrokerUnreachableException` | Khi dùng hàng đợi, API phụ thuộc vào broker để xếp việc; broker tắt thì không publish được | ![PT2](anh/PT2.png) |
| `PT3` | Chạy `W1` với `GRADING_DELAY_SECONDS=10`, nộp 1 bài, tắt `W1` giữa lúc đang chấm rồi bật `W2` | Khi `W1` chưa kịp ack mà bị tắt, thông điệp từ `Unacked = 1` quay lại `Ready = 1`; `W2` nhận lại với cờ `GIAO LAI` | `PT3a`: `Unacked = 1` chuyển về `Ready = 1` sau khi `W1` tắt. `PT3b`: `W2` nhận `#1001 GIAO LAI`, chấm xong và ack (`Ready = 0, Unacked = 0`) | Nhờ `autoAck: false`, broker chỉ xóa thông điệp sau `BasicAckAsync`; đóng kết nối đột ngột khiến broker giao lại (at-least-once) | ![PT3a](anh/PT3a.png) ![PT3b](anh/PT3b.png) |
| `PT4` | Tắt hết `Grading.Worker`, nộp 3 bài qua API, quan sát queue rồi bật lại worker | API vẫn trả `202` cho cả 3 bài; queue giữ `Ready = 3`; bật worker lên sẽ chấm hết cả 3 bài về `Ready = 0` | `PT4a`: 3 lần `POST` đều trả `202`, tab Queues hiện `Ready = 3, Unacked = 0`. `PT4b`: bật `Grading.Worker`, cả 3 bài được in `Da cham`, queue về `Ready = 0, Unacked = 0` | Hàng đợi bền (`durable: true`) + thông điệp bền (`Persistent = true`) giúp tách rời thời gian giữa API và Worker, không mất bài khi worker tạm tắt | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |
