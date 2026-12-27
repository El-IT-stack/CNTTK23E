# AsyncQueueSubmissionSystem — EduSubmit Chấm Bài Nền (Bài 6 - Phần 3)

Áp dụng hàng đợi RabbitMQ và Worker vào **EduSubmit** để tách rời bước **nhận bài nộp** (`Submission.Api`, trả `202 Accepted` ngay sau ~10 ms) khỏi bước **chấm bài nền** (`Grading.Worker`, chạy 2 giây/bài, không mở cổng HTTP).

---

## 1. Cấu trúc thư mục

```text
AsyncQueueSubmissionSystem/
├─ AsyncQueueSubmissionSystem.slnx
├─ .gitignore
├─ requests.http                                 (10 ca REST cổng 5000, gồm BT1 & phá thử)
├─ README.md
└─ src/
   ├─ EduSubmit.Contracts/Messages.cs            (MessagingNames + 4 record, có BT1 Priority = 1)
   ├─ Submission.Api/                            (Producer · ASP.NET Core Minimal API · cổng 5000)
   │  ├─ Properties/launchSettings.json          (http://localhost:5000)
   │  ├─ appsettings.json                        ("RabbitMq": { "HostName": "localhost" })
   │  └─ Program.cs                              (POST /api/submissions -> 202, GET status, sync-demo, validation BT1)
   └─ Grading.Worker/                            (Consumer · Console · không mở cổng)
      └─ Program.cs                              (QueueDeclare durable, BasicQos prefetch=1, autoAck=false, in priority)
```

---

## 2. Giải thích kiến trúc & Cơ chế hoạt động (Tiêu chí 3 — Slide 65)

### 2.1. Vì sao `POST /api/submissions` trả `202 Accepted` thay vì `200 OK`?
- **`200 OK`** mang nghĩa thao tác đã hoàn tất và kết quả chấm nằm ngay trong thân phản hồi (buộc máy khách chờ trọn 2 giây hoặc 2 phút như Bài 5).
- **`202 Accepted`** (kèm header `Location` và `statusUrl`) mang nghĩa máy chủ **đã tiếp nhận hợp lệ và đưa bài vào hàng đợi**, quá trình chấm sẽ thực hiện bất đồng bộ ở tiến trình nền. Nhờ đó API phản hồi sau **~10 ms**, giải phóng luồng HTTP và chịu được tải đột biến lúc sát hạn nộp.

### 2.2. Sơ đồ luồng 5 bước (tách rời thời gian)

```text
[1] Máy khách ── POST /api/submissions (JSON) ──> [Submission.Api :5000]
[2] Máy khách <── 202 Accepted + submissionId + statusUrl ──┘     │
                                                                  │ [3] Publish GradingJobMessage (Persistent)
                                                                  ▼
                                               [RabbitMQ :5672 | queue: edusubmit.grading.jobs]
                                                                  │
                                                                  │ [4] Deliver (notify, prefetch=1, autoAck=false)
                                                                  ▼
                                               [Grading.Worker (không mở cổng)]
                                                 └─> [5] Chấm 2 giây -> In "Da cham..." -> BasicAckAsync
```

### 2.3. Ý nghĩa `Ready` và `Unacked` trong RabbitMQ Management (`http://localhost:15672`)
- **`Ready`:** Số thông điệp đang nằm chờ trong hàng đợi, chưa được giao cho worker nào (ví dụ khi tắt `Grading.Worker` rồi gửi 3 bài thì `Ready = 3, Unacked = 0`).
- **`Unacked`:** Số thông điệp broker đã giao cho worker xử lý nhưng **chưa nhận được `BasicAckAsync`**. Nếu worker sập giữa chừng trước khi ACK, RabbitMQ tự động chuyển các thông điệp `Unacked` đó quay lại trạng thái `Ready` và giao lại (`GIAO LAI` — cờ `ea.Redelivered = true`) cho worker khác (đảm bảo **at-least-once**).

### 2.4. BT2 — Bảng phân chia 3 worker (`W1`, `W2`, `W3`) xử lý 10 bài nộp (Competing Consumers)
Kết quả chạy thực tế với 3 tiến trình `Grading.Worker` (`GRADING_DELAY_SECONDS=2`, `prefetchCount=1`) đồng thời chấm 10 bài nộp liên tiếp (`#1006` → `#1015`):
- **Tổng thời gian thực tế đo được:** **`8,59 giây`** (nhanh hơn ~2,3 lần so với 1 worker chạy tuần tự ~20 giây) mà **không cần sửa bất kỳ dòng mã nào của `Submission.Api`**.
- **Không có bài nộp nào bị chấm trùng.**

| Worker | Lệnh chạy | Danh sách bài đã chấm (đo thực tế) | Số bài |
|---|---|---|---:|
| `W1` | `$env:WORKER_NAME="W1"; $env:GRADING_DELAY_SECONDS="2"; dotnet run --project src/Grading.Worker` | `#1006 (SV01)`, `#1009 (SV04)`, `#1012 (SV07)`, `#1015 (SV10)` | **4** |
| `W2` | `$env:WORKER_NAME="W2"; $env:GRADING_DELAY_SECONDS="2"; dotnet run --project src/Grading.Worker` | `#1007 (SV02)`, `#1010 (SV05)`, `#1013 (SV08)` | **3** |
| `W3` | `$env:WORKER_NAME="W3"; $env:GRADING_DELAY_SECONDS="2"; dotnet run --project src/Grading.Worker` | `#1008 (SV03)`, `#1011 (SV06)`, `#1014 (SV09)` | **3** |
| **Tổng** | **3 competing consumers (`8,59 s`)** | **10 bài `#1006..#1015` (0 trùng lặp)** | **10** |

### 2.5. BT4 — Trả lời: Nếu `Notification.Worker` nghe CÙNG hàng đợi `edusubmit.grading.jobs` thì sao? Cách sửa?
- **Kết quả:** **Cả hai KHÔNG cùng nhận được mỗi bài.** Vì RabbitMQ áp dụng mô hình **competing consumers** (chia việc) trên cùng một hàng đợi: mỗi thông điệp chỉ giao cho **1 consumer duy nhất**. Do đó `Notification.Worker` sẽ lấy mất một phần thông điệp khỏi hàng đợi khiến những bài đó **không bao giờ được `Grading.Worker` chấm** (trạng thái kẹt ở `Processing` mãi mãi).
- **Cách sửa (Đề xuất Fanout Exchange — Bài 7):** Không cho hai dịch vụ có nhiệm vụ khác nhau đọc chung 1 queue. Thay vào đó:
  1. `Submission.Api` (hoặc `Grading.Worker` sau khi chấm xong) publish sự kiện (ví dụ `SubmissionGraded`) tới một **Fanout Exchange** (ví dụ `edusubmit.events`).
  2. Mỗi dịch vụ tạo **hàng đợi riêng** (`edusubmit.notifications`, `edusubmit.audit.logs`) và bind vào Fanout Exchange đó.
  3. Fanout Exchange tự động **sao chép** mỗi sự kiện tới tất cả các hàng đợi đã bind, đảm bảo mọi dịch vụ đều nhận đủ thông điệp độc lập.

---

## 3. Hướng dẫn chạy đủ 3 cửa sổ

```powershell
# Cửa sổ 1: RabbitMQ (Docker Desktop phải đang chạy)
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management

# Cửa sổ 2: Submission.Api (cổng 5000)
cd AsyncQueueSubmissionSystem
dotnet run --project src/Submission.Api --urls http://localhost:5000

# Cửa sổ 3: Grading.Worker (không mở cổng)
cd AsyncQueueSubmissionSystem
dotnet run --project src/Grading.Worker
```

---

## 4. Ảnh minh chứng kết quả (`../anh/`)

- **Chạy đúng (`CD1`, `CD2`):**
  - ![CD1](../anh/CD1.png)
  - ![CD2](../anh/CD2.png)
- **4 ca phá thử (`PT1`, `PT2`, `PT3a/PT3b`, `PT4a/PT4b`):**
  - **PT1 (thiếu `answerText` → API `202`, worker lỗi `NullReferenceException`, `Unacked = 1`):** ![PT1](../anh/PT1.png)
  - **PT2 (tắt RabbitMQ → `500 BrokerUnreachableException`):** ![PT2](../anh/PT2.png)
  - **PT3 (tắt `W1` giữa lúc chấm → `Unacked 1` về `Ready 1` → `W2` in `GIAO LAI`):** ![PT3a](../anh/PT3a.png) ![PT3b](../anh/PT3b.png)
  - **PT4 (tắt worker, nộp 3 bài `Ready = 3` → bật lại về `Ready = 0`):** ![PT4a](../anh/PT4a.png) ![PT4b](../anh/PT4b.png)

---

## 5. Bảng phá thử EduSubmit hàng đợi (Slide 59 — Bắt buộc ca thiếu `answerText`)

| Thao tác | Dự đoán trước khi chạy | Kết quả thật / Đối chiếu | Giải thích |
|---|---|---|---|
| `POST /api/submissions` **thiếu `answerText`** *(PT1 — bắt buộc)* | API vẫn trả `202`, `Grading.Worker` lỗi `NullReferenceException` trước khi ACK làm `Unacked = 1` kẹt mãi. | API trả **`202 Accepted`** (`submissionId: 1002`), worker `[W1]` log **`NullReferenceException`** trước khi ACK, RabbitMQ giữ **`Ready = 0, Unacked = 1`** (khớp ảnh `PT1.png`). | Không validate đầu vào ở API biên khiến thông điệp hỏng lọt vào hàng đợi và làm tắc worker (`Unacked = 1`). |
| `POST /api/submissions` với JSON hỏng `{ abc` | Minimal API từ chối đọc body, trả `400`, hàng đợi không tăng | `400 Bad Request`; `Ready` trong RabbitMQ không đổi | ASP.NET Core từ chối JSON sai cú pháp trước khi gọi `PublishAsync`. |
| `POST /api/submissions` với `priority: 9` (BT1) | API kiểm tra miền `1..3` và trả `400` | `400 Bad Request` (`"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."`) | Validation hợp đồng ở cửa vào giúp chỉ công việc hợp lệ mới đi vào hàng đợi. |
| Tắt RabbitMQ rồi gọi `POST /api/submissions` | API không nối được broker → trả `500` | `500 Internal Server Error` (`BrokerUnreachableException`) | Dù tách rời với worker, hệ thống chuyển phụ thuộc sẵn sàng sang broker RabbitMQ nên phải vận hành broker ổn định. |
| Đổi tên `GradingQueue` ở worker sang tên khác | Worker chạy không lỗi nhưng không nhận được bài nào | Worker chờ mãi; trang `15672` xuất hiện 2 hàng đợi khác tên | Dùng chung hằng số `MessagingNames.GradingQueue` trong `EduSubmit.Contracts` để tránh lệch tên hàng đợi. |
| Tắt `Grading.Worker` giữa lúc đang chấm (`GRADING_DELAY_SECONDS=10`) | Thông điệp từ `Unacked = 1` quay về `Ready = 1` và được worker khác nhận với cờ `GIAO LAI` | `Unacked 1 → Ready 1`; bật `W2` nhận lại cùng `submissionId` kèm cờ `GIAO LAI` | Nhờ `autoAck: false` và chỉ `BasicAckAsync` sau khi chấm xong (at-least-once delivery). |
