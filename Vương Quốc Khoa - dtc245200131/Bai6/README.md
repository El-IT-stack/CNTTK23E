# BÀI 6: XỬ LÝ BẤT ĐỒNG BỘ VỚI HÀNG ĐỢI VÀ WORKER SERVICE (RABBITMQ)

- **Học phần:** Phát triển ứng dụng phân tán
- **Sinh viên thực hiện:** Vương Quốc Khoa — `dtc245200131` — Lớp `CNTTK23E`
- **Công nghệ:** C# / .NET 10, ASP.NET Core Minimal API, .NET Worker Service (`BackgroundService`), `RabbitMQ.Client 7.2.2`, Docker (`rabbitmq:3-management`)
- **Đủ 4 project:** `MessageSender`, `TaskProcessor`, `Submission.Api`, `Grading.Worker` (kèm thư viện hợp đồng `Messaging.Contracts` và `EduSubmit.Contracts`).

---

## 1. Cấu trúc thư mục

```text
Vương Quốc Khoa - dtc245200131/Bai6/
├─ README.md                                  # Báo cáo giải thích 3 câu, ảnh chạy đúng & bảng phá thử có ảnh
├─ anh/                                       # Ảnh minh chứng chạy thật (<= 1 MB, có MSSV & mã commit 14d48397)
│  ├─ CD1.png                                 # Chạy đúng 4 project (MessageSender, TaskProcessor, Submission.Api, Grading.Worker + BT1)
│  ├─ CD2.png                                 # Trang quản trị RabbitMQ http://localhost:15672/#/queues (Ready, Unacked)
│  ├─ PT1.png                                 # Phá thử 1: Gửi thiếu answerText (API 202, Worker lỗi, Unacked = 1)
│  ├─ PT2.png                                 # Phá thử 2: Tắt RabbitMQ rồi POST (500 BrokerUnreachableException)
│  ├─ PT3a.png                                # Phá thử 3 (trước): W1 đang chấm (Unacked = 1)
│  ├─ PT3b.png                                # Phá thử 3 (sau): Tắt W1 -> Ready = 1 -> W2 nhận GIAO LAI -> Ready = 0
│  ├─ PT4a.png                                # Phá thử 4 (trước): Tắt worker, nộp 3 bài -> API 202, Ready = 3
│  └─ PT4b.png                                # Phá thử 4 (sau): Bật worker -> chấm hết 3 bài, Ready 3 về 0
├─ TaskQueueDemo/                             # Phần 2: MessageSender + TaskProcessor
│  ├─ TaskQueueDemo.slnx
│  ├─ .gitignore
│  ├─ README.md
│  └─ src/ (Messaging.Contracts, MessageSender, TaskProcessor)
└─ AsyncQueueSubmissionSystem/                # Phần 3: Submission.Api + Grading.Worker (EduSubmit)
   ├─ AsyncQueueSubmissionSystem.slnx
   ├─ .gitignore
   ├─ requests.http                           # 10 ca REST cổng 5000 (mỗi request có dòng # Mong đợi: ...)
   ├─ README.md
   └─ src/ (EduSubmit.Contracts, Submission.Api, Grading.Worker)
```

---

## 2. Ảnh chạy đúng (`Bai6/anh/CD1.png`, `Bai6/anh/CD2.png`)

### CD1 — Chạy đúng 4 project (`MessageSender`, `TaskProcessor`, `Submission.Api :5000` trả `202`, `Grading.Worker` in `"Da cham"`, BT1 `priority=3` → `202`, `priority=9` → `400`)
![CD1](anh/CD1.png)

### CD2 — Trang quản trị RabbitMQ `http://localhost:15672/#/queues` tab **Queues** hiển thị `demo.task.queue` (`Ready = 2, Unacked = 0`) và `edusubmit.grading.jobs` (`Ready = 1, Unacked = 0`)
![CD2](anh/CD2.png)

---

## 3. Trả lời 3 câu giải thích

### Câu 1: Vì sao `POST /api/submissions` trả `202 Accepted` thay vì `200 OK`? Sơ đồ luồng 5 bước
- **`200 OK`** có nghĩa thao tác đã hoàn tất và kết quả chấm nằm ngay trong phản hồi (buộc máy khách giữ kết nối HTTP chờ trọn 2 giây hoặc nhiều phút khi cao điểm).
- **`202 Accepted`** (kèm header `Location` và `statusUrl`) có nghĩa `Submission.Api` **đã tiếp nhận hợp lệ và đẩy công việc vào hàng đợi RabbitMQ**, việc chấm sẽ chạy bất đồng bộ ở tiến trình nền `Grading.Worker`. Nhờ tách rời thời gian, API phản hồi rất nhanh, giải phóng luồng HTTP và chịu được tải đột biến lúc sát hạn nộp bài.

**Sơ đồ luồng 5 bước:**
```text
[1] Client ── POST /api/submissions (JSON) ──> [Submission.Api :5000]
[2] Client <── 202 Accepted + submissionId + statusUrl ──┘      │
                                                                │ [3] BasicPublishAsync (Persistent=true)
                                                                ▼
                                           [RabbitMQ :5672 | queue: edusubmit.grading.jobs (durable)]
                                                                │
                                                                │ [4] Deliver (prefetch=1, autoAck=false)
                                                                ▼
                                           [Grading.Worker (không mở cổng HTTP)]
                                             └─> [5] Chấm 2s -> In "Da cham..." -> BasicAckAsync
```

### Câu 2: Ý nghĩa `Ready` và `Unacked` trong RabbitMQ (và cơ chế không mất bài khi worker sập)
- **`Ready`:** Số thông điệp đang nằm chờ trong hàng đợi, chưa giao cho worker nào (ví dụ khi tắt `Grading.Worker` và nộp 3 bài thì `Ready = 3, Unacked = 0`).
- **`Unacked`:** Số thông điệp RabbitMQ đã giao cho một worker xử lý nhưng **chưa nhận `BasicAckAsync`**. Vì consumer dùng `autoAck: false` và chỉ ACK sau khi chấm xong:
  - Nếu worker gặp lỗi giữa chừng mà không ACK/NACK, thông điệp kẹt ở `Unacked = 1` (như **PT1**).
  - Nếu worker bị tắt đột ngột trước lúc ACK, RabbitMQ phát hiện kênh đóng và tự động chuyển thông điệp từ `Unacked = 1` về `Ready = 1`, rồi giao lại (`ea.Redelivered = true`, log **`GIAO LAI`**) cho worker khác (như **PT3a → PT3b**), đảm bảo **at-least-once delivery** không mất bài nộp.

### Câu 3: Mở rộng nhiều worker (BT2 — Competing Consumers) và bài toán thêm `Notification.Worker` (BT4 — Fanout Exchange)
- **BT2 (3 worker `W1/W2/W3` chấm 10 bài với `prefetchCount = 1`):**
  Khi chạy đồng thời 3 `Grading.Worker` cùng đọc hàng đợi `edusubmit.grading.jobs`, RabbitMQ chia việc theo mô hình **Competing Consumers** (mỗi bài chỉ giao cho **đúng 1 worker**, không trùng lặp), giảm thời gian chấm 10 bài × 2 giây từ ~20 giây xuống **`8,59 giây`** mà không cần sửa `Submission.Api`:

  | Worker | Danh sách mã bài chấm thực tế | Số bài |
  |---|---|---:|
  | `W1` | `#1006`, `#1009`, `#1012`, `#1015` | 4 |
  | `W2` | `#1007`, `#1010`, `#1013` | 3 |
  | `W3` | `#1008`, `#1011`, `#1014` | 3 |
  | **Tổng** | **10 bài (0 trùng lặp, hoàn thành trong 8,59s)** | **10** |

- **BT4 (Nếu `Notification.Worker` nghe CÙNG hàng đợi `edusubmit.grading.jobs` thì sao? Cách sửa?):**
  - **Hậu quả:** Hai dịch vụ **không cùng nhận được mỗi bài** vì RabbitMQ chia việc trên cùng 1 hàng đợi (mỗi thông điệp chỉ giao cho 1 consumer). `Notification.Worker` sẽ lấy mất một phần thông điệp khiến những bài đó **không bao giờ được `Grading.Worker` chấm**.
  - **Cách sửa (Fanout Exchange):** Publish sự kiện tới một **Fanout Exchange** (ví dụ `edusubmit.events`). Mỗi dịch vụ tạo **hàng đợi riêng** (`edusubmit.grading.jobs`, `edusubmit.notifications`) và bind vào Fanout Exchange đó để mỗi bên nhận trọn vẹn bản sao thông điệp độc lập.

---

## 4. Bảng phá thử có ảnh minh chứng (`Bai6/anh/PT1.png` … `PT4b.png`)

*(Mọi ảnh chụp đều chạy trực tiếp tại `F:\Code_demo\CNTTK23E\Vương Quốc Khoa - dtc245200131\Bai6` ở mã commit `14d48397`.)*

| Ca | Thao tác | Dự đoán | Kết quả thật (khớp ảnh) | Giải thích | Ảnh |
|---|---|---|---|---|---|
| **PT1** | Gửi `POST /api/submissions` **thiếu `answerText`** (`{"assignmentId":1,"studentId":"dtc245200131"}`) khi `Grading.Worker [W1]` đang chạy | API vẫn trả `202 Accepted`; `Grading.Worker` lỗi khi đọc `AnswerText` null trước lúc ACK, làm RabbitMQ giữ `Unacked = 1` | API trả **`HTTP 202 Accepted`** (`submissionId: 1002`); `[W1]` log **`LOI cham submission 1002: NullReferenceException ... (chua ACK -> RabbitMQ giu Unacked=1)`**; `rabbitmqctl` báo **`edusubmit.grading.jobs  Ready=0  Unacked=1`** | Không kiểm tra đầu vào ở API biên khiến thông điệp lỗi lọt vào hàng đợi; worker ném ngoại lệ trước khi gọi `BasicAckAsync` nên broker giữ mãi ở `Unacked = 1`. Cần validate tại API (`400`) và/hoặc `BasicNackAsync(requeue: false)` ở worker. | ![PT1](anh/PT1.png) |
| **PT2** | Tắt container RabbitMQ (`docker stop edusubmit-rabbitmq`) rồi gửi `POST /api/submissions` | `Submission.Api` không mở được kết nối TCP tới cổng `5672` và trả `500` kèm `BrokerUnreachableException` | Sau `docker stop edusubmit-rabbitmq`, `POST /api/submissions` trả **`HTTP 500 Internal Server Error`**: **`RabbitMQ.Client.Exceptions.BrokerUnreachableException: None of the specified endpoints were reachable (Connection failed, host 127.0.0.1:5672)`** | Dù API đã tách rời khỏi worker, broker RabbitMQ trở thành điểm trung gian bắt buộc để nhận việc; broker sập thì API không thể publish nên phải đảm bảo tính sẵn sàng cho broker. | ![PT2](anh/PT2.png) |
| **PT3** | Bật `W1` (`GRADING_DELAY_SECONDS=15`), nộp 1 bài (`#1003`) → kiểm tra `Unacked` (**PT3a**); tắt đột ngột `W1` trước lúc ACK → kiểm tra `Ready` → bật `W2` (**PT3b**) | Lúc `W1` đang chấm: `Unacked = 1`; sau khi tắt `W1`: chuyển về `Ready = 1`; bật `W2` nhận lại cùng bài kèm cờ `GIAO LAI` và chấm xong về `Ready = 0, Unacked = 0` | **PT3a:** `W1` nhận `#1003` (`cham 15s...`), RabbitMQ **`Ready=0, Unacked=1`**. **PT3b:** Sau `Stop-Process Grading.Worker`, RabbitMQ chuyển **`Ready=1, Unacked=0`**; bật `W2` in **`[W2] Nhan #1003 (priority=1) GIAO LAI, cham 2s...`** và **`Da cham submission 1003`** → cuối cùng **`Ready=0, Unacked=0`** | Nhờ `autoAck: false` và chỉ `BasicAckAsync` sau khi chấm xong, việc tắt đột ngột worker không làm mất bài; broker tự trả về hàng đợi và đánh dấu `ea.Redelivered = true` (`GIAO LAI`). | ![PT3a](anh/PT3a.png)<br>![PT3b](anh/PT3b.png) |
| **PT4** | Tắt toàn bộ `Grading.Worker`, nộp 3 bài liên tiếp `POST /api/submissions` (**PT4a**); sau đó bật lại `Grading.Worker [W1]` (**PT4b**) | Khi worker tắt, API vẫn trả `202` cả 3 lần và RabbitMQ tích trữ `Ready = 3`; khi bật lại worker, cả 3 bài được chấm lần lượt và `Ready` giảm từ `3` về `0` | **PT4a:** `Grading.Worker: DA TAT (0 tien trinh)`, cả 3 `POST` trả **`HTTP 202 Accepted`** (`#1004, #1005, #1006`), RabbitMQ **`Ready=3, Unacked=0`**. **PT4b:** Bật `[W1]` tự động nhận và in **`Da cham submission 1004, 1005, 1006`**, RabbitMQ giảm về **`Ready=0, Unacked=0`** | Hàng đợi `durable: true` cùng thông điệp `Persistent = true` đóng vai trò bộ đệm tách rời thời gian (temporal decoupling): sinh viên vẫn nộp bài bình thường ngay cả khi dịch vụ chấm đang bảo trì hoặc tạm tắt. | ![PT4a](anh/PT4a.png)<br>![PT4b](anh/PT4b.png) |

---

## 5. Hướng dẫn chạy nhanh & kiểm thử `requests.http`

```powershell
# 1. Chạy RabbitMQ (cổng AMQP 5672 và giao diện quản trị http://localhost:15672, guest/guest)
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management

# 2. Chạy Phần 2 (TaskQueueDemo)
cd TaskQueueDemo
dotnet run --project src/MessageSender -- 5
dotnet run --project src/TaskProcessor

# 3. Chạy Phần 3 (AsyncQueueSubmissionSystem)
cd ../AsyncQueueSubmissionSystem
dotnet run --project src/Submission.Api --urls http://localhost:5000
dotnet run --project src/Grading.Worker
```

Mở [AsyncQueueSubmissionSystem/requests.http](./AsyncQueueSubmissionSystem/requests.http) (10 ca đầy đủ, mỗi request đều có dòng `# Mong đợi: ...`) để kiểm thử lần lượt các ca REST API, BT1 (`priority=3`/`9`) và các ca phá thử.
