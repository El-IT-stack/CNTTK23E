# Bài 6 – Hệ thống chấm bài bất đồng bộ với RabbitMQ (`AsyncQueueSubmissionSystem`)

- **Họ và tên:** Vàng Thị Sinh
- **Mã sinh viên:** `dtc241200007`
- **Lớp:** `CNTTK23E`
- **Nhánh:** `bai6-v2-dtc241200007`
- **Môi trường:** Windows 10, .NET, RabbitMQ 4.4.2, Erlang 29.2 (`http://localhost:15672` – `guest` / `guest`)

---

## 1. Vì sao API `POST /api/submissions` trả mã `202 Accepted` thay vì `200 OK`?

Trong kiến trúc hàng đợi bất đồng bộ (Message Queue):
- `Submission.Api` **chưa chấm bài ngay** khi nhận HTTP request. Thay vào đó, API chỉ kiểm tra dữ liệu đầu vào hợp lệ, ghi nhận bài nộp ở trạng thái `Processing` (in-memory) rồi **đẩy công việc (job)** vào hàng đợi `edusubmit.grading.jobs` trên RabbitMQ.
- Do việc chấm điểm thực tế được `Grading.Worker` xử lý sau ở nền (mất thời gian trễ ~2s/bài), trả về **`202 Accepted`** phản ánh đúng ngữ nghĩa HTTP: *yêu cầu đã được tiếp nhận để xử lý bất đồng bộ, nhưng chưa hoàn tất tại thời điểm phản hồi*.

---

## 2. Luồng xử lý 5 bước

1. Client gửi `POST /api/submissions` kèm JSON gồm `assignmentId`, `studentId`, `answerText`, `priority` (1–3).
2. `Submission.Api` validate dữ liệu đầu vào (JSON hợp lệ, đủ `answerText`, `priority` trong khoảng cho phép). Nếu sai sẽ trả `400 Bad Request` và không đẩy vào queue.
3. Nếu hợp lệ, `Submission.Api` tạo `submissionId` (ví dụ `1001`, `1002`, `1003`), lưu trạng thái `Processing` và publish message lên hàng đợi `edusubmit.grading.jobs` trên RabbitMQ, đồng thời trả ngay **`202 Accepted`** kèm `statusUrl`.
4. `Grading.Worker` lắng nghe hàng đợi `edusubmit.grading.jobs`, lần lượt nhận từng job, mô phỏng chấm bài (delay 2 giây) và in log điểm số (`Da cham submission ...`).
5. Sau khi chấm xong, worker gửi xác nhận `ack` để RabbitMQ gỡ message khỏi hàng đợi (`Ready` và `Unacked` giảm về `0`).

> **Lưu ý về trạng thái `GET /api/submissions/{id}`:** Trong bản demo này, `Submission.Api` lưu trạng thái in-memory và không nhận callback/event cập nhật ngược lại từ `Grading.Worker`, nên khi gọi `GET` sau khi worker đã chấm xong, `status` trả về từ API vẫn là `Processing`.

---

## 3. Sự khác nhau khi tắt `Grading.Worker` so với tắt RabbitMQ Broker? Khi Worker tắt giữa chừng lúc đang chấm thì điều gì xảy ra?
- **Tắt `Grading.Worker` (ca CD1/PT3):** `Submission.Api` vẫn hoạt động bình thường, nhận bài và trả **`202 Accepted`**; job nằm chờ an toàn trên hàng đợi `edusubmit.grading.jobs` (`Ready`). Khi bật lại Worker, các bài tồn đọng được tiếp tục nhận và chấm xong (`Ready = 0`).
- **Tắt RabbitMQ Broker (PT4):** Mất thành phần trung chuyển tin nhắn nên `Submission.Api` không publish được và trả **`500 Internal Server Error`** (lỗi kết nối broker). Vì vậy trong thực tế, Broker là hạ tầng lõi cần có cơ chế dự phòng (cluster / HA).
- **Tắt `Grading.Worker` giữa lúc đang chấm / nhiều worker cùng đọc một hàng đợi:** Khi Worker dừng trước khi hoàn tất xác nhận (`ack`) hoặc rớt kết nối, message chưa được xóa khỏi queue nên Broker giữ lại/đưa về trạng thái sẵn sàng để giao lại cho Worker khác (hoặc Worker sau khi khởi động lại), tránh mất bài. Khi có nhiều worker cùng lắng nghe một hàng đợi (với giới hạn `prefetch` phù hợp), tải chấm được chia đều và mỗi job chỉ do một worker xử lý tại một thời điểm. Nếu hệ thống có thêm luồng thông báo/sự kiện (ví dụ `Notification.Worker` hoặc kênh đẩy trạng thái), phần này tách riêng với luồng chấm để rớt kết nối thông báo không làm mất job chấm điểm — client vẫn đối chiếu lại trạng thái cuối qua REST (`GET`).

---

## 4. Hướng dẫn chạy

```powershell
# 1. Đảm bảo dịch vụ RabbitMQ đang chạy
Get-Service RabbitMQ

# 2. Cửa sổ 1: Chạy Submission.Api (cổng 5000)
cd "D:\ThuchanhPTUDPT\vts_v2\CNTTK23E\Vàng Thị Sinh - dtc241200007\Bai6\AsyncQueueSubmissionSystem"
dotnet run --project src/Submission.Api

# 3. Cửa sổ 2: Chạy Grading.Worker
cd "D:\ThuchanhPTUDPT\vts_v2\CNTTK23E\Vàng Thị Sinh - dtc241200007\Bai6\AsyncQueueSubmissionSystem"
dotnet run --project src/Grading.Worker
```

Giao diện quản trị RabbitMQ: `http://localhost:15672` (tài khoản `guest` / `guest`).

---

## 5. Kết quả kiểm thử & Ảnh minh chứng

### 5.1. Ca `CD1` – Gửi 3 bài khi chưa bật Worker (`202 Accepted`, `Ready = 3`)

- Khi `Grading.Worker` đang tắt, gửi 3 request `POST /api/submissions` (`#1001`, `#1002`, `#1003`) đều trả mã **`202`**.
- Trên RabbitMQ Management (`localhost:15672/#/queues`), hàng đợi `edusubmit.grading.jobs` giữ nguyên **`Ready = 3`**, **`Unacked = 0`**, **`Total = 3`**.

![Minh chứng CD1 - Ready = 3 trên RabbitMQ](../anh/CD1.png)

### 5.2. Ca `CD2` – Bật Worker xử lý toàn bộ bài tồn đọng (`Ready = 0`)

- Sau khi khởi động `Grading.Worker [W1]`, worker lần lượt nhận và chấm xong 3 bài `#1001`, `#1002`, `#1003` (`score=6`, tổng `3`).
- Trên RabbitMQ Management, hàng đợi `edusubmit.grading.jobs` trở về **`Ready = 0`**, **`Unacked = 0`**.

![Minh chứng CD2 - Worker chấm xong và Ready = 0](../anh/CD2.png)

---

### 5.3. Bảng tổng hợp các ca phá thử (`PT1` – `PT4`)

| Mã ca | Tình huống kiểm thử | Kết quả thực tế | Giải thích |
| :--- | :--- | :--- | :--- |
| **PT1** | Gửi JSON hỏng (`{ abc`) và gửi thiếu trường bắt buộc `answerText` | Cả 2 đều trả mã lỗi **`400`**. Log `Submission.Api` ghi nhận `InvalidJsonRequestBody` với JSON hỏng. | API chặn dữ liệu sai ngay ở đầu vào, không đẩy message lỗi vào hàng đợi (worker không nhận bài rác). |
| **PT2** | Gửi `priority` không hợp lệ (`priority = 9`) | Trả mã lỗi **`400`**, worker không nhận thêm bài. | Hệ thống kiểm tra miền giá trị hợp lệ của `priority` trước khi publish vào RabbitMQ. |
| **PT3** | Dừng (`Ctrl+C`) và bật lại `Grading.Worker` khi đang chạy | Worker dừng in `Da dung`, sau khi bật lại tiếp tục lắng nghe và chấm bình thường các bài tồn đọng (PT3a gửi `#1005`; PT3b dùng ảnh cũ có đường dẫn MSSV). | Đảm bảo thao tác dừng/khởi động lại worker an toàn, kết nối lại hàng đợi `edusubmit.grading.jobs`. |
| **PT4** | Tắt và bật lại dịch vụ `RabbitMQ` (`Stop-Service` / `Start-Service RabbitMQ`) rồi gửi `POST /api/submissions` | Khi tắt RabbitMQ, API trả mã lỗi **`500 Internal Server Error`** (PT4a). Khi bật lại RabbitMQ, gửi lại POST thành công trả **`202` / `Processing`** (`#1009`, PT4b). | Khi message broker ngừng hoạt động, API không thể đưa job vào hàng đợi nên ném lỗi 500; khi broker chạy lại thì luồng publish phục hồi. |

#### Ảnh minh chứng các ca phá thử

**PT1 – JSON hỏng và thiếu `answerText` (trả `400`):**

![Minh chứng PT1](../anh/PT1.png)

**PT2 – `priority` không hợp lệ (`priority = 9`, trả `400`):**

![Minh chứng PT2](../anh/PT2.png)

**PT3 – Dừng và bật lại `Grading.Worker`:**

![Minh chứng PT3a](../anh/PT3a.png)
![Minh chứng PT3b](../anh/PT3b.png)

**PT4 – Tắt và bật dịch vụ RabbitMQ rồi gửi POST:**

![Minh chứng PT4a](../anh/PT4a.png)
![Minh chứng PT4b](../anh/PT4b.png)