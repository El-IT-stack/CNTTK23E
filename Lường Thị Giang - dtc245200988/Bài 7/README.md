# BÁO CÁO THỰC HÀNH BÀI 7: HỆ THỐNG THÔNG BÁO HƯỚNG SỰ KIỆN (EduSubmit 7.3)

- **Họ và tên:** Lường Thị Giang
- **MSSV:** `dtc245200988`
- **Lớp:** `CNTT K23E`
- **Hạ tầng:** RabbitMQ (Topic Exchange `edusubmit.submission.events`, Queue công việc `edusubmit.grading.jobs`)

---

## Phần 2 – Mô hình Publish/Subscribe với `PubSubDemo`

Thư mục dự án: `PubSubDemo/` gồm `EventContracts`, `EventPublisher` và `EventSubscriber` giao tiếp qua Topic Exchange `demo.events`.

### Kịch bản kiểm thử (PT1 – PT4)

| Kịch bản | Mục tiêu                            | Thao tác thực hiện                                                                                                                 | Kết quả mong đợi & Thực tế                                                                                                  | Ảnh minh chứng         |
| :------- | :---------------------------------- | :--------------------------------------------------------------------------------------------------------------------------------- | :-------------------------------------------------------------------------------------------------------------------------- | :--------------------- |
| **PT1**  | Wildcards (`*`, `#`)                | Chạy các subscriber với pattern `order.*`, `order.paid`, `#.failed`. Phát các sự kiện với routing key khác nhau.                   | `order.*` nhận đúng sự kiện 1 từ sau `order.`; `#.failed` nhận mọi sự kiện kết thúc bằng `.failed`.                         | `PT1.png`              |
| **PT2**  | Persistence (Lưu trữ bền vững)      | Dừng subscriber, phát sự kiện từ `EventPublisher`, sau đó bật lại subscriber.                                                      | Queue bền (`durable: true`) giữ lại toàn bộ tin nhắn; khi bật lại subscriber vẫn nhận đủ tin.                               | `PT2a.png`, `PT2b.png` |
| **PT3**  | Routing Errors (Lỗi định tuyến)     | Phát sự kiện với routing key không khớp với bất kỳ binding nào.                                                                    | Publisher không báo lỗi, tin nhắn không được định tuyến vào queue nào và bị exchange loại bỏ (silent drop).                 | `PT3.png`              |
| **PT4a** | Idempotency (Chống trùng lặp – BẬT) | Giữ nguyên khối kiểm tra `processedIds.TryAdd(evt.EventId, 0)` và chạy `EventPublisher -- dup`.                                    | Subscriber xử lý sự kiện lần 1 (`lan 1`), phát hiện trùng `EventId` ở lần 2 và in `Bo qua trung lap` (vẫn `BasicAckAsync`). | `PT4a.png`             |
| **PT4b** | Idempotency (Chống trùng lặp – TẮT) | Comment khối `if (!processedIds.TryAdd(...))` trong `EventSubscriber/Program.cs` (dòng 60–66) và chạy lại `EventPublisher -- dup`. | Subscriber xử lý **cả 2 lần** cho cùng một `EventId` (`EVT-0988-0cb321`), in cả `(lan 1)` và `(lan 2 - TRUNG)`.             | `PT4b.png`             |

---

## Phần 3 – Hệ thống thông báo hướng sự kiện (`EventDrivenNotificationSystem`)

### Kiến trúc & Các thành phần

| Dịch vụ / Project               | Vai trò                                                                                                                                                                                   | Cổng / Kết nối          |
| :------------------------------ | :---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | :---------------------- |
| **`EduSubmit.Contracts`**       | Chứa hằng số tên exchange/queue/routing key (`MessagingNames`), các record `GradingJobMessage`, `SubmissionReceivedEvent`, `SubmissionGradedEvent`, DTO phản hồi và `StudentInfo`.        | Thư viện dùng chung     |
| **`Submission.Api`**            | Nhận request `POST /api/submissions`, trả về `202 Accepted` ngay lập tức (`status: "Processing"`), đẩy job vào `edusubmit.grading.jobs` và (BT1) phát thêm sự kiện `submission.received`. | `http://localhost:5200` |
| **`Grading.Worker`**            | Lắng nghe job từ `edusubmit.grading.jobs`, chấm bài và phát sự kiện `submission.graded` lên exchange `edusubmit.submission.events`.                                                       | Background Worker       |
| **`Notification.Api`**          | Sở hữu queue riêng `edusubmit.notifications.submission-graded` bind với `submission.graded`, lưu thông báo tạm thời và đẩy real-time xuống client qua SignalR.                            | `http://localhost:5300` |
| **`Submission.RealtimeClient`** | Kết nối SignalR tới `Notification.Api` để nhận thông báo `SubmissionGraded` theo nhóm `submission:{id}`.                                                                                  | Console Client          |

### Cách chạy hệ thống

Mở các cửa sổ Terminal tại thư mục `EventDrivenNotificationSystem/`:

```powershell
# Terminal 1: Submission.Api
dotnet run --project src/Submission.Api

# Terminal 2: Grading.Worker
dotnet run --project src/Grading.Worker

# Terminal 3: Notification.Api
dotnet run --project src/Notification.Api

# Terminal 4: Analytics.Worker (BT1)
dotnet run --project src/Analytics.Worker
```

Sau đó mở file `requests.http` và gửi lần lượt các request kiểm thử (ca 3: `POST /api/submissions`).

---

## Phần 4 – Kiểm thử tích hợp (Luồng End-to-End)

1. Gửi request ca 3 (`POST http://localhost:5200/api/submissions`) từ `requests.http`:

- API trả về `HTTP/1.1 202 Accepted` với `"submissionId": 98801`, `"status": "Processing"`.

2. `Submission.Api` đẩy job vào hàng đợi `edusubmit.grading.jobs` và phát sự kiện `submission.received`.
3. `Grading.Worker` nhận job, chấm bài (`submission 98801: score=8`) và phát sự kiện `submission.graded` lên exchange `edusubmit.submission.events`.
4. `Notification.Api` nhận sự kiện `submission.graded`, gửi thông báo SignalR vào nhóm `submission:98801`.
5. `Analytics.Worker` (dịch vụ thứ ba, độc lập) đồng thời nhận cả hai sự kiện `submission.received` và `submission.graded`, cập nhật thống kê chính xác mà **không cần sửa `Grading.Worker` hay `Notification.Api`**.

---

## Phần 5 – Bài tập mở rộng

### BT1 (Cộng điểm, ảnh `B7.png`): Dịch vụ `Analytics.Worker`

- **Mục tiêu:** Thêm dịch vụ thứ ba đếm số bài đã nhận và số bài đã chấm mà không sửa `Grading.Worker` và `Notification.Api`.
- **Các thay đổi đã thực hiện:**
  1. **`EduSubmit.Contracts/Messages.cs`:**
  - Thêm hằng `SubmissionReceivedRoutingKey = "submission.received"`.
  - Thêm hằng `AnalyticsQueue = "edusubmit.analytics.submission-events"`.
  - Thêm record `SubmissionReceivedEvent(int SubmissionId, int AssignmentId, string StudentId, DateTimeOffset ReceivedAt)`.
  2. **`Submission.Api/Program.cs`:**
- Bổ sung phương thức `PublishReceivedEventAsync` để sau khi đẩy job vào `GradingQueue`, API phát thêm sự kiện `submission.received` lên exchange `edusubmit.submission.events`. 3. **`Analytics.Worker` (project console mới):**
- Khai báo exchange `edusubmit.submission.events` (loại `Topic`, `durable: true`) và hàng đợi bền riêng `edusubmit.analytics.submission-events`.
  - Bind hai routing key: `submission.received` và `submission.graded`.
  - Đặt `ClientProvidedName = $"Analytics.Worker-{StudentInfo.Mssv}"`.
  - Đếm số bài theo `eventArgs.RoutingKey` và in thống kê ra màn hình.
- **Kết quả chạy thực tế (`B7.png`):**
  - `Submission.Api`: `[dtc245200988] Nhan bai 98801, da day job va phat event submission.received`
  - `Analytics.Worker`:
    ```text
    [dtc245200988] [10:37:42] submission.received  {"SubmissionId":98801,"AssignmentId":1,"StudentId":"dtc245200988","ReceivedAt":"2026-12-23T03:37:41.7124215+00:00"}
    [dtc245200988]   Thong ke: da nhan 1 bai, da cham 0 bai
    [dtc245200988] [10:37:43] submission.graded  {"SubmissionId":98801,"AssignmentId":1,"StudentId":"dtc245200988","Score":8,"Status":"Graded","GradedAt":"2026-12-23T03:37:43.8951243+00:00"}
    [dtc245200988]   Thong ke: da nhan 1 bai, da cham 1 bai
    ```
- **Ảnh minh chứng:** `B7.png`

### Câu hỏi thảo luận / Mở rộng

- **Vì sao trong BT3 khi ghi tệp `notifications.jsonl` bị lỗi thì dùng `BasicNackAsync(..., requeue: false)` thay vì `requeue: true`?**
  - Vì nếu lỗi xuất phát từ bản chất dữ liệu (poison message) hoặc lỗi cố định (như hết quyền ghi/đầy đĩa), việc để `requeue: true` sẽ khiến message bị đẩy ngược lại hàng đợi và tiêu thụ liên tục trong vòng lặp vô hạn, gây quá tải CPU/log. Dùng `requeue: false` (kết hợp Dead-Letter Exchange nếu cần) giúp loại bỏ hoặc cách ly tin lỗi để xử lý sau.
- **Muốn `Submission.Api` đổi trạng thái `Processing -> Graded` mà không để worker gọi trực tiếp API thì làm thế nào?**
  - Cho `Submission.Api` tự đóng vai trò một **Subscriber** trên exchange `edusubmit.submission.events` (tạo queue bền riêng bind vào routing key `submission.graded`). Khi `Grading.Worker` chấm xong và phát sự kiện `submission.graded`, `Submission.Api` nhận sự kiện và tự cập nhật trạng thái trong `SubmissionStore`/CSDL sang `Graded` mà hai dịch vụ vẫn tách rời hoàn toàn (loose coupling).

---

## Tổng hợp ảnh minh chứng (thư mục `anh/`)

| Nhóm                                           | Ảnh minh chứng                                                       |
| :--------------------------------------------- | :------------------------------------------------------------------- |
| **Chuẩn bị (RabbitMQ mang MSSV)**              | `B1.png`                                                             |
| **PubSubDemo (P6: 3 / 2 / 5)**                 | `B2.png`, `B3.png`                                                   |
| **EduSubmit (SignalR end-to-end)**             | `B4.png`, `B5.png`                                                   |
| **EduSubmit (`requests.http` ca 1–8)**         | `B6.png`                                                             |
| **Phá thử (PT1 – PT4)**                        | `PT1.png`, `PT2a.png`, `PT2b.png`, `PT3.png`, `PT4a.png`, `PT4b.png` |
| **Bài tập mở rộng (BT1 – `Analytics.Worker`)** | `B7.png`                                                             |
