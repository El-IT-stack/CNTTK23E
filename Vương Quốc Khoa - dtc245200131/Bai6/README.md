# BÀI 6: XỬ LÝ BẤT ĐỒNG BỘ VỚI HÀNG ĐỢI VÀ WORKER SERVICE (RABBITMQ)

- **Học phần:** Phát triển ứng dụng phân tán
- **Sinh viên thực hiện:** Vương Quốc Khoa — `dtc245200131` — Lớp `CNTTK23E`
- **Công nghệ:** C# / .NET 10, ASP.NET Core Minimal API, .NET Worker Service (`BackgroundService`), `RabbitMQ.Client 7.2.2`, Docker (`rabbitmq:3-management`)

---

## 1. Cấu trúc thư mục Bài 6

```text
Bai6/
├─ README.md                                  # Tổng quan, bảng đối chiếu tiêu chí & ảnh kết quả 01..08
├─ AnhKetQua/                                 # Toàn bộ ảnh chụp kết quả thật (01..08 & BT2)
├─ TaskQueueDemo/                             # PHẦN 2: Kỹ thuật RabbitMQ & Worker Service
│  ├─ TaskQueueDemo.slnx
│  ├─ .gitignore
│  ├─ README.md
│  └─ src/
│     ├─ Messaging.Contracts/                 # QueueNames + TaskMessage
│     ├─ MessageSender/                       # Producer Console (5 việc, tam-thoi, hong, priority)
│     └─ TaskProcessor/                       # Worker Service (BackgroundService, prefetch, ack/nack)
└─ AsyncQueueSubmissionSystem/                # PHẦN 3: EduSubmit chấm bài nền bất đồng bộ
   ├─ AsyncQueueSubmissionSystem.slnx
   ├─ .gitignore
   ├─ requests.http                           # 10 ca REST cổng 5000 (gồm BT1 priority 3/9 & phá thử)
   ├─ README.md                               # Giải thích 202, luồng 5 bước, Ready/Unacked, BT2, BT4, Phá thử
   └─ src/
      ├─ EduSubmit.Contracts/                 # MessagingNames + 4 record (có BT1 Priority = 1)
      ├─ Submission.Api/                      # REST Producer cổng 5000 -> trả 202 Accepted
      └─ Grading.Worker/                      # Console Consumer -> chấm nền 2s -> in "Da cham" + priority
```

---

## 2. Đối chiếu tiêu chí nộp Bài 6 (Slide 65 & Thông báo 17/12/2026)

| Tiêu chí | Điểm | Yêu cầu bắt buộc | Trạng thái |
|---|---:|---|---|
| **1. Chạy được** | 4 | Build 0 lỗi; `TaskQueueDemo` gửi/nhận; `POST :5000` trả `202`; `Grading.Worker` in `"Da cham"`; **BT1** `priority` (1–3, sai → `400`). | **HOÀN TẤT & PASS 100%** |
| **2. `requests.http`** | 2 | ≥ 6 ca: `GET /`, nộp đúng (`202`), hỏi trạng thái, `404`, thiếu `answerText`, JSON hỏng, ghi chú ca tắt RabbitMQ. | **HOÀN TẤT (10 ca)** tại [AsyncQueueSubmissionSystem/requests.http](./AsyncQueueSubmissionSystem/requests.http) |
| **3. Giải thích** | 2 | `README`: vì sao `202`; vẽ luồng 5 bước; `Ready/Unacked`; bảng **BT2** (`8,59s`: W1=4, W2=3, W3=3); trả lời **BT4** (Fanout Exchange). | **HOÀN TẤT** tại [AsyncQueueSubmissionSystem/README.md](./AsyncQueueSubmissionSystem/README.md) |
| **4. Phá thử** | 1 | Bảng ≥ 4 dòng, 4 cột (**bắt buộc ca thiếu `answerText`**). | **HOÀN TẤT** (6 dòng ở `TaskQueueDemo` & 6 dòng ở `AsyncQueueSubmissionSystem`) |
| **5. Git & PR** | 1 | **≥ 8 commit theo bước**; không `bin/`, `obj/`; PR `Bai6 - dtc245200131 - Vương Quốc Khoa`; chỉ sửa thư mục của mình. | **HOÀN TẤT (9 commit theo bước)** |

---

## 3. Ảnh chụp kết quả chạy thật (`Bai6/AnhKetQua/`)

### 01 — Build 0 lỗi (cả 2 Solution `TaskQueueDemo.slnx` và `AsyncQueueSubmissionSystem.slnx`)
![01 Build 0 loi](./AnhKetQua/01-build-0-loi.png)

### 02 — `MessageSender` gửi 5 việc (`Ready = 5`) và 2 `TaskProcessor` (`W1`, `W2`) chia việc + `ack/nack` (`tam-thoi`, `hong`, `gap 3`)
![02a MessageSender Ready 5](./AnhKetQua/02a-messagesender-ready-5.png)
![02b TaskProcessor W1](./AnhKetQua/02b-taskprocessor-w1-ack-nack.png)
![02c TaskProcessor W2](./AnhKetQua/02c-taskprocessor-w2-ack-nack.png)

### 03 — `POST /api/submissions` trả `202 Accepted` (tắt `Grading.Worker` → `edusubmit.grading.jobs` có `Ready = 3`)
![03 POST tra 202 Ready 3](./AnhKetQua/03-post-202-ready-3.png)

### 04 — `Grading.Worker` in `"Da cham submission ... priority=3"`
![04 Grading Worker in Da cham](./AnhKetQua/04-grading-worker-da-cham.png)

### 05 — RabbitMQ Queues (`Ready / Unacked`) & BT3 (`Unacked = 1` → tắt `W1` → `Ready = 1` → `W2` nhận `GIAO LAI`)
![05 RabbitMQ Queues Ready Unacked BT3](./AnhKetQua/05-rabbitmq-queues-ready-unacked-bt3.png)

### 06 & 07 — BT1 (`priority = 3` → `202`, `priority = 9` → `400`) và kết quả kiểm thử `requests.http` đủ 8 ca (`GET /`, `202`, `400`, `200`, `404`, `sync-demo 2030 ms`)
![06 07 BT1 va requests http](./AnhKetQua/06-07-bt1-priority-va-requests-http.png)

### 08 — Các ca phá thử (thiếu `answerText` → `400`, `priority = 9` → `400`, JSON hỏng → `400`, `404`, tắt RabbitMQ → `500`)
![08 Cac ca pha thu](./AnhKetQua/08-cac-ca-pha-thu.png)

### 09 — BT2: 3 worker `W1` (4 bài), `W2` (3 bài), `W3` (3 bài) chạy song song chấm 10 bài trong `8,59 giây` (0 trùng lặp)
![09a BT2 Worker W1](./AnhKetQua/09a-bt2-3-worker-w1.png)
![09b BT2 Worker W2](./AnhKetQua/09b-bt2-3-worker-w2.png)
![09c BT2 Worker W3](./AnhKetQua/09c-bt2-3-worker-w3.png)
