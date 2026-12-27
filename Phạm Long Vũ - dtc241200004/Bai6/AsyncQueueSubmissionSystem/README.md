# Bài 6 — Phần thực hành 2: EduSubmit (`AsyncQueueSubmissionSystem`)

Chuyển việc chấm bài trong **EduSubmit** sang xử lý bất đồng bộ bằng **RabbitMQ** (`edusubmit.grading.jobs`): `Submission.Api` nhận bài, đẩy việc vào hàng đợi và trả `202 Accepted` ngay (~10 ms); `Grading.Worker` chạy nền để chấm bài (2 giây/bài) và chỉ gửi `BasicAckAsync` sau khi chấm xong.

## 1. Giải thích kiến trúc & luồng 5 bước

### Vì sao API trả `202 Accepted` thay vì `200 OK`?
- `200 OK` dùng cho thao tác đồng bộ khi kết quả đã có sẵn trong phản hồi.
- Khi chấm bài mất 2 giây–2 phút, giữ kết nối HTTP chờ chấm xong sẽ làm nghẽn luồng chính, dễ timeout và dễ lỗi dây chuyền khi dịch vụ chấm tắt.
- `202 Accepted` báo cho máy khách biết: **hệ thống đã tiếp nhận bài hợp lệ, đang xử lý ở nền**, kèm `submissionId` và `statusUrl` (`/api/submissions/{id}`) để hỏi lại sau.

### Luồng 5 bước
1. **Bước 1:** Máy khách gửi `POST /api/submissions` tới `Submission.Api` (cổng `5000`).
2. **Bước 2:** `Submission.Api` cấp `submissionId`, lưu trạng thái `"Processing"` vào `SubmissionStore`.
3. **Bước 3:** `Submission.Api` đóng gói `GradingJobMessage` (JSON, `Persistent = true`) và publish vào hàng đợi `edusubmit.grading.jobs` qua default exchange `""`.
4. **Bước 4:** `Submission.Api` trả `HTTP/1.1 202 Accepted` ngay cho máy khách; RabbitMQ đẩy thông điệp tới một `Grading.Worker` đang rảnh (`BasicQosAsync` với `prefetchCount: 1`).
5. **Bước 5:** `Grading.Worker` chấm bài 2 giây, in kết quả ra màn hình rồi mới gửi `BasicAckAsync` để RabbitMQ xóa thông điệp khỏi hàng đợi.

### Ý nghĩa `Ready` và `Unacked` trên RabbitMQ (`http://localhost:15672`)
- **`Ready`:** Số thông điệp đang nằm chờ trong hàng đợi, chưa có worker nào nhận.
- **`Unacked`:** Số thông điệp đã được giao cho worker xử lý nhưng worker chưa gửi `ack` (nếu worker sập trước khi `ack`, thông điệp tự quay lại `Ready` để worker khác nhận lại).

---

## 2. Bài tập cuối chương (BT1 – BT4)

### BT1 (Bắt buộc): Thêm `Priority`
- Thêm `int Priority = 1` vào cuối `SubmitAssignmentRequest` và `GradingJobMessage` trong `EduSubmit.Contracts/Messages.cs` (giữ tương thích ngược với client/worker cũ).
- `Submission.Api` kiểm tra `StudentId`/`AnswerText` không rỗng và `Priority` trong `1..3` (sai → trả `400 Bad Request`).
- `Grading.Worker` in kèm `priority=...` khi nhận và sau khi chấm xong.

### BT2: Chạy 3 `Grading.Worker` cùng lúc, gửi 10 bài
Mỗi thông điệp trong một hàng đợi chỉ được giao cho **đúng 1 worker** theo cơ chế **competing consumers** (nhờ `prefetchCount: 1`, worker nào xong trước sẽ nhận tiếp).

| Worker | Bài đã chấm | Ảnh minh chứng |
| --- | --- | --- |
| W1 | Xem ảnh `W1.png` (chia đều cùng W2, W3) | ![W1](../anh/W1.png) |
| W2 | Xem ảnh `W2.png` (chia đều cùng W1, W3) | ![W2](../anh/W2.png) |
| W3 | Xem ảnh `W3.png` (chia đều cùng W1, W2) | ![W3](../anh/W3.png) |
| **Tổng** | **Không bài nào trùng** | **10 bài** |

### BT3: Tắt worker trước khi `ack`, bật lại quan sát giao lại
- Khi chạy `W1` với `GRADING_DELAY_SECONDS=10` và gửi 1 bài: lúc đang chấm thấy `Ready = 0, Unacked = 1`.
- Tắt ngang `W1` (`Ctrl+C`) trước khi `ack`: thông điệp quay lại hàng đợi (`Ready = 1, Unacked = 0`).
- Bật worker khác (`W2` hoặc bật lại `W1`): worker nhận lại bài kèm cờ `GIAO LAI` (`ea.Redelivered = true`) và chấm xong.
- Ảnh chụp `Ready`/`Unacked` trước và sau: xem ở bảng Phá thử mục **PT3** (`PT3a1.png`, `PT3a2.png`, `PT3b1.png`, `PT3b2.png`).

### BT4: `Notification.Worker` nghe cùng hàng đợi
- **Kết quả:** Nếu `Notification.Worker` lắng nghe chung hàng đợi `edusubmit.grading.jobs`, RabbitMQ sẽ **chia đều thông điệp** giữa `Grading.Worker` và `Notification.Worker`. Những bài rơi vào `Notification.Worker` sẽ **không được chấm** và kẹt trạng thái `"Processing"` mãi mãi.
- **Đề xuất sửa (Bài 7):** Tách thành **mỗi dịch vụ một hàng đợi riêng** nối với một **`fanout` exchange** (hoặc `Grading.Worker` sau khi chấm xong sẽ phát sự kiện `SubmissionGraded` vào `fanout` exchange để `Notification.Worker` và `Audit.Worker` cùng nhận bản sao).

---

## 3. Phá thử (Slide 59) & Ảnh minh chứng

| Mã | Thao tác | Dự đoán | Kết quả thật | Giải thích | Ảnh minh chứng |
| --- | --- | --- | --- | --- | --- |
| **PT1** | `POST` thiếu `answerText` | API từ chối ngay nếu có kiểm tra đầu vào | `400 Bad Request` (`studentId va answerText la bat buoc.`) | Kiểm tra `IsNullOrWhiteSpace(request.AnswerText)` ở `Submission.Api` nên không đẩy rác vào hàng đợi | ![PT1](../anh/PT1.png) |
| **PT2** | `POST` JSON hỏng `{ abc` | Minimal API báo lỗi cú pháp JSON | `400 Bad Request`, không vào hàng đợi | ASP.NET Core Minimal API tự từ chối khi deserialize body thất bại | ![PT2](../anh/PT2.png) |
| **PT3** | Tắt `Grading.Worker` → nộp 3 bài → bật lại worker | Bài nằm chờ trong hàng đợi, bật lại thì tự chấm hết | PT3a: API trả `202`, `Ready = 3`; PT3b: bật worker chấm hết 3 bài (`Ready = 0`) | Tách rời thời gian: hàng đợi `durable: true` giữ việc khi worker tắt | ![PT3a1](../anh/PT3a1.png)<br>![PT3a2](../anh/PT3a2.png)<br>![PT3b1](../anh/PT3b1.png)<br>![PT3b2](../anh/PT3b2.png) |
| **PT4** | Tắt RabbitMQ rồi `POST` → bật lại RabbitMQ rồi `POST` | Tắt RabbitMQ thì API không gửi được | PT4a: `500 BrokerUnreachableException`; PT4b: bật lại trả `202 Accepted` | Phụ thuộc chuyển từ worker sang message broker | ![PT4a](../anh/PT4a.png)<br>![PT4b](../anh/PT4b.png) |
| *(Thêm)* | `POST` với `priority: 9` | API từ chối vì ngoài khoảng `1..3` | `400 Bad Request` (`priority chi nhan 1..3`) | Kiểm tra hợp lệ ở cửa vào API (BT1) | — |

## 4. Ảnh chạy được (CD1, CD2)

- **CD1** (`Submission.Api` cổng `5000` + `POST /api/submissions` trả `202 Accepted`, có ca `priority: 3`): ![CD1](../anh/CD1.png)
- **CD2** (`Grading.Worker` nhận việc, chấm 2 giây, in `Da cham submission ...` và `ack`): ![CD2](../anh/CD2.png)

---

## 5. Cách chạy 3 cửa sổ

```powershell
# Cửa sổ 1: RabbitMQ
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management

# Cửa sổ 2: Submission.Api (cổng 5000)
cd AsyncQueueSubmissionSystem
dotnet run --project src/Submission.Api

# Cửa sổ 3: Grading.Worker
cd AsyncQueueSubmissionSystem
dotnet run --project src/Grading.Worker
```

Dùng `requests.http` để gửi các ca kiểm tra.
