# Bài 6: Xử lý bất đồng bộ với hàng đợi và Worker Service (RabbitMQ)

- **Sinh viên:** Vàng Thị Sinh – `dtc241200007` 
- **Môn học:** Phát triển ứng dụng phân tán 

---

## 1. Cấu trúc thư mục

```text
Bai6/
├── TaskQueueDemo/
│   ├── TaskQueueDemo.slnx
│   └── src/
│       ├── Messaging.Contracts/
│       ├── MessageSender/
│       └── TaskProcessor/
└── AsyncQueueSubmissionSystem/
    ├── AsyncQueueSubmissionSystem.slnx
    ├── requests.http
    ├── README.md
    └── src/
        ├── EduSubmit.Contracts/
        │   └── Messages.cs
        ├── Submission.Api/
        │   ├── Program.cs
        │   ├── appsettings.json
        │   └── Properties/launchSettings.json
        ├── Grading.Worker/
        │   └── Program.cs
        └── Notification.Worker/
            └── Program.cs
```

---

## 2. Trạng thái môi trường thực tế và minh chứng

> **Ghi chú trung thực về môi trường:** Hiện tại trên máy cá nhân chưa cài và chạy được **Docker Desktop** / **RabbitMQ** thực tế do ổ đĩa hệ thống (`C:`) chỉ còn trống khoảng **0.23 GB** (gây lỗi `Installer failed with exit code: 8` và `ERROR_DISK_FULL` khi cập nhật WSL).
>
> - **Mục 01 (Build):** Cả hai solution `TaskQueueDemo` và `AsyncQueueSubmissionSystem` đã được biên dịch (`dotnet build`) đạt `0 Error(s)`.
> - **Mục 02–08 (Chạy với RabbitMQ & ảnh minh chứng `Bai6/AnhKetQua/`):** Chưa thể chụp ảnh kết quả chạy thực tế với broker (`5672` / `15672`) do thiếu dung lượng ổ đĩa để bật Docker/RabbitMQ trên máy này.

---

## 3. Hướng dẫn chạy khi có môi trường RabbitMQ

### Bước 1: Bật RabbitMQ broker
- Dùng Docker:
  ```powershell
  docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
  ```
- Hoặc mở dịch vụ RabbitMQ cài sẵn trên máy, sau đó truy cập giao diện quản trị tại `http://localhost:15672` (`guest` / `guest`).

### Bước 2: Chạy `Submission.Api` (Cửa sổ 1 – cổng 5000)
```powershell
dotnet run --project src/Submission.Api
```

### Bước 3: Thử nộp bài khi CHƯA bật worker (Thí nghiệm 1 – tách rời thời gian)
Mở `requests.http` bằng extension **REST Client** và gửi các ca `POST /api/submissions`:
- API trả về ngay **`202 Accepted`** (dự kiến ~10 ms) kèm `Location: /api/submissions/1001` và `status: "Processing"`.
- Trên trang `http://localhost:15672` → tab **Queues** → hàng đợi `edusubmit.grading.jobs` tăng `Ready` tương ứng số bài đã nộp, `Unacked = 0`.

### Bước 4: Bật `Grading.Worker` (Cửa sổ 2)
```powershell
dotnet run --project src/Grading.Worker
```
- Các bài tồn đọng được chấm lần lượt (mỗi bài 2 giây) và in ra `Da cham submission ...`.
- Tab **Queues** trở về `Ready = 0`, `Unacked = 0`.

---

## 4. Giải thích kiến trúc

### Vì sao `POST /api/submissions` trả `202 Accepted` thay vì `200 OK`?
- **`200 OK`** có nghĩa là yêu cầu đã xử lý xong và kết quả cuối cùng (điểm số) đã nằm ngay trong phản hồi (như Bài 5 đồng bộ phải chờ chấm 2 giây).
- **`202 Accepted`** có nghĩa là máy chủ **đã tiếp nhận** bài nộp và đẩy việc vào hàng đợi thành công, nhưng việc chấm bài sẽ diễn ra **bất đồng bộ ở tiến trình nền**. Nhờ đó máy khách nhận phản hồi nhanh (~10 ms), không bị nghẽn kết nối HTTP và có thể hỏi lại trạng thái qua `statusUrl`.

### Luồng xử lý 5 bước

```mermaid
flowchart LR
    C["Sinh viên (Client)"] -- "1. POST /api/submissions" --> A["Submission.Api :5000 (Producer)"]
    A -- "2. 202 Accepted + statusUrl" --> C
    A -- "3. BasicPublishAsync (JSON)" --> Q["RabbitMQ :5672 (edusubmit.grading.jobs)"]
    Q -- "4. Deliver (notify)" --> W["Grading.Worker (Consumer)"]
    W -- "5. Chấm 2s -> BasicAckAsync" --> Q
```

1. **Client → API:** Sinh viên gửi `POST /api/submissions` kèm bài làm.
2. **API → Client:** API kiểm tra đầu vào, cấp `submissionId`, lưu trạng thái `Processing` và trả ngay `202 Accepted` kèm `statusUrl`.
3. **API → RabbitMQ:** API đóng gói `GradingJobMessage` (JSON, `Persistent = true`) và đẩy vào hàng đợi bền `edusubmit.grading.jobs`.
4. **RabbitMQ → Worker:** Broker chủ động đẩy thông điệp tới một `Grading.Worker` đang rảnh (cơ chế *notify* + `prefetch = 1`).
5. **Worker → RabbitMQ:** Worker chấm bài (giả lập 2 giây), chỉ khi chấm xong mới gọi `BasicAckAsync` để broker xóa thông điệp khỏi hàng đợi.

### Ý nghĩa `Ready` và `Unacked` trong RabbitMQ Management (`http://localhost:15672`)
- **`Ready`:** Số thông điệp đang nằm chờ trong hàng đợi, chưa được giao cho worker nào.
- **`Unacked`:** Số thông điệp broker đã giao cho worker đang xử lý nhưng worker chưa gửi `BasicAckAsync`. Nếu worker tắt đột ngột trước khi ack, thông điệp ở trạng thái `Unacked` sẽ quay về `Ready` để giao lại.

---

## 5. Bài tập BT1 – BT4

### BT1 (Bắt buộc): Thêm `Priority` và kiểm tra đầu vào (trả 400)
- Đã thêm `int Priority = 1` ở cuối `SubmitAssignmentRequest` và `GradingJobMessage` (giá trị mặc định `= 1` để tương thích ngược).
- `POST /api/submissions` đã cài đặt kiểm tra đầu vào:
  - Thiếu `studentId` hoặc `answerText` → trả `400 Bad Request`.
  - `priority` ngoài khoảng `1..3` (ví dụ `priority = 9`) → trả `400 Bad Request`.
- `Grading.Worker` in rõ `priority=...` khi nhận và sau khi chấm xong.

### BT2: Chạy 3 `Grading.Worker` cùng lúc, gửi 10 bài (Competing Consumers)
```powershell
$env:WORKER_NAME="W1"; dotnet run --project src/Grading.Worker
$env:WORKER_NAME="W2"; dotnet run --project src/Grading.Worker
$env:WORKER_NAME="W3"; dotnet run --project src/Grading.Worker
```
| Worker | Phân chia công việc (lý thuyết) | Số bài dự kiến |
| --- | --- | --- |
| **W1** | Nhận từng bài khi rảnh (`prefetch = 1`) | ~3 |
| **W2** | Nhận từng bài khi rảnh (`prefetch = 1`) | ~3 |
| **W3** | Nhận từng bài khi rảnh (`prefetch = 1`) | ~4 |
| **Tổng** | Không trùng lặp, mỗi bài 1 worker chấm | **10** |

*Ghi chú: Chưa đo được ID bài thực tế trên máy do chưa bật được RabbitMQ.*

### BT3: Tắt worker trước khi ack và bật lại
- Khi chạy W1 với `GRADING_DELAY_SECONDS=10` và gửi 1 bài, trên trang 15672 sẽ thấy `Ready = 0`, `Unacked = 1`.
- Khi tắt W1 trước khi gọi `BasicAckAsync`, thông điệp quay lại `Ready = 1`.
- Khi bật W2, W2 nhận lại bài đó với cờ `Redelivered = true` (`GIAO LAI`) và chấm xong (đảm bảo **at-least-once**).

### BT4: `Notification.Worker` nghe CÙNG hàng đợi `edusubmit.grading.jobs`
- **Phân tích:** Cả hai **KHÔNG** cùng nhận một bài nộp. Vì nghe chung một hàng đợi, RabbitMQ chia thông điệp theo mô hình *competing consumers*. Do `Notification.Worker` không có độ trễ 2 giây, nó sẽ lấy mất phần lớn bài nộp khiến các bài đó không được chấm.
- **Đề xuất cách sửa (Fanout Exchange – Bài 7):** Tạo một **`fanout` exchange** và gắn **mỗi dịch vụ một hàng đợi riêng** (`queue.grading`, `queue.notification`) bind vào exchange đó để mỗi thông điệp được sao chép tới cả hai dịch vụ.

---

## 6. Bảng Phá thử

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| --- | --- | --- | --- |
| Chạy/kết nối khi chưa có Docker và RabbitMQ | Không kết nối được broker và không chạy được luồng hàng đợi thực tế | Chưa chạy được Docker/RabbitMQ trên máy do ổ `C:` chỉ còn `0.23 GB` trống (`exit code: 8` / `ERROR_DISK_FULL`) | Cần có broker RabbitMQ hoạt động tại cổng `5672` để publish và consume thông điệp qua AMQP |
| POST thiếu `answerText` | Nếu API không kiểm tra sẽ lỗi ở worker/kẹt `Unacked`; đã sửa BT1 thì API trả `400 Bad Request` ngay | Đã cài đặt kiểm tra đầu vào ở `Submission.Api` (chưa test end-to-end với broker thật) | Kiểm tra dữ liệu đầu vào sớm ngay tại API giúp tránh đẩy dữ liệu thiếu vào hàng đợi |
| POST JSON hỏng `{ abc` | API không đọc được thân JSON và trả lỗi `400 Bad Request` ngay | Chưa test trực tiếp với server/broker đang chạy | Minimal API tự từ chối ngay bước parse JSON body |
| Đổi tên `GradingQueue` ở worker khác với API | Worker không báo lỗi nhưng không nhận được bài nào vì nghe nhầm hàng đợi | Chưa kiểm chứng trực tiếp trên trang quản trị `15672` | `QueueDeclareAsync` tự tạo hàng đợi mới nếu gõ khác tên |
| Chạy `Notification.Worker` nghe chung hàng đợi với `Grading.Worker` | Hai worker tranh nhau thông điệp khiến nhiều bài không được chấm | Chưa chạy kiểm chứng trực tiếp do chưa có broker | Một hàng đợi = chia việc (competing consumers), muốn cùng nhận phải dùng `fanout` |
| Tắt `Grading.Worker` giữa lúc đang chấm (chưa ack) | Bài đang chấm dở không mất mà quay lại hàng đợi (`Ready`) | Chưa chạy kiểm chứng trực tiếp do chưa có broker | Nhờ `autoAck: false` và chỉ gọi `BasicAckAsync` sau khi chấm xong |