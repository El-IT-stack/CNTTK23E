# Báo cáo Bài 6: Xử lý bất đồng bộ với Hàng đợi (RabbitMQ) và Worker Service

- **Sinh viên thực hiện:** Lý Thị Hà
- **Mã sinh viên:** `dtc241200006`
- **Lớp:** CNTT K23E – Học phần *Phát triển ứng dụng phân tán* (ICTU)
- **Thư mục bài nộp:** `Lý Thị Hà - dtc241200006/Bai6/`
- **Mã commit ngắn kiểm thử (`git rev-parse --short HEAD`):** `5c2743fb` (và các commit sửa bổ sung trên cùng nhánh PR)
- **Môi trường chạy thật:** Windows PowerShell · .NET SDK `10.0.403` · Docker Desktop · RabbitMQ `3.13.7` (`rabbitmq:3-management`) · `RabbitMQ.Client` `7.2.2`

---

## 1. Kiến trúc thư mục `Bai6/` và công nghệ sử dụng

```text
Lý Thị Hà - dtc241200006/Bai6/
├── .gitignore                                  # Loại trừ bin/, obj/, .vs/ theo chuẩn .NET
├── README.md                                   # Báo cáo đầy đủ: 3 câu giải thích, minh chứng CD1–CD2, bảng phá thử PT1–PT4, BT1–BT4, ôn tập
├── anh/                                        # Ảnh minh chứng chấm điểm (PNG <= 1 MB, chụp Win+Shift+S, rõ MSSV + commit ngắn)
│   ├── CD1.png                                 # Chạy đúng 4 project (MessageSender, TaskProcessor, Submission.Api, Grading.Worker)
│   ├── CD2.png                                 # RabbitMQ Management 15672 (tab Queues) + rabbitmqctl list_queues
│   ├── PT1.png                                 # Phá thử 1: POST thiếu answerText -> 400 Bad Request, không đưa rác vào queue
│   ├── PT2.png                                 # Phá thử 2: docker stop edusubmit-rabbitmq -> POST trả 500 BrokerUnreachableException
│   ├── PT3a.png                                # Phá thử 3a: W1 đang chấm (30s) -> Ready = 0, Unacked = 1, Consumers = 1
│   ├── PT3b.png                                # Phá thử 3b: Tắt đột ngột W1 -> Ready = 1 -> W2 nhận #1006 (GIAO LAI) & ACK
│   ├── PT4a.png                                # Phá thử 4a: Tắt Worker, nộp 3 bài #1002..#1004 -> Ready = 3, Unacked = 0
│   ├── PT4b.png                                # Phá thử 4b: Bật lại W1 chấm đủ 3 bài #1002..#1004 -> Ready = 0, Unacked = 0
│   └── *_vscode.png                            # Bộ ảnh chạy thử bổ sung bằng VS Code REST Client (lưu đối chiếu thêm)
├── TaskQueueDemo/                              # Phần 2: Solution demo hàng đợi cơ bản + Luyện tập PI 6.2
│   ├── .gitignore
│   ├── TaskQueueDemo.slnx
│   └── src/
│       ├── Messaging.Contracts/                # QueueNames.TaskQueue ("demo.task.queue"), TaskMessage
│       ├── MessageSender/                      # Project 1: Producer CLI (N việc, tam-thoi, hong, priority 1..3)
│       └── TaskProcessor/                      # Project 2: Worker Service (BackgroundService, autoAck=false, prefetch=1)
└── AsyncQueueSubmissionSystem/                 # Phần 3: Hệ thống EduSubmit chấm bài bất đồng bộ + BT1–BT4
    ├── .gitignore
    ├── AsyncQueueSubmissionSystem.slnx
    ├── requests.http                           # 12 ca kiểm thử HTTP cổng 5000 (mỗi request có dòng # Mong đợi: ...)
    └── src/
        ├── EduSubmit.Contracts/                # MessagingNames.GradingQueue ("edusubmit.grading.jobs"), DTO + Priority (BT1)
        ├── Submission.Api/                     # Project 3: Minimal API cổng 5000 (202 Accepted, validate, sync-demo, callback PUT)
        ├── Grading.Worker/                     # Project 4: Worker chấm bài nền (autoAck=false, prefetch=1, Redelivered)
        └── Notification.Worker/                # Nâng cao BT4: Minh họa lỗi giành tin nhắn khi nghe chung 1 hàng đợi
```

---

## 2. Trả lời 3 câu giải thích trọng tâm & Sơ đồ luồng 5 bước

### Giải thích 1: Vì sao API trả `202 Accepted` thay vì `200 OK` và vì sao cần tách bằng RabbitMQ?
- Khi chấm bài **đồng bộ** (kiểm chứng qua `POST /api/submissions/sync-demo`), kết nối HTTP bị giữ suốt quá trình chấm bài (**2.015 ms** đo thực tế cho 1 bài). Nếu 300 sinh viên nộp bài sát hạn chót `23:59`, máy chủ web cạn kiệt luồng xử lý, dễ gây timeout hoặc nghẽn toàn bộ hệ thống.
- Khi dùng **hàng đợi RabbitMQ**, `Submission.Api` chỉ làm 3 việc nhẹ: kiểm tra đầu vào → đóng gói `GradingJobMessage` đẩy vào hàng đợi bền (`edusubmit.grading.jobs`, `durable: true`, `Persistent: true`) → trả ngay **`HTTP/1.1 202 Accepted`** (dưới 50 ms) kèm header `Location: /api/submissions/{id}` và trạng thái `Processing`.
- **`200 OK`** mang nghĩa công việc đã xử lý xong và thân phản hồi đã có kết quả điểm cuối cùng; **`202 Accepted`** phản ánh đúng ngữ nghĩa HTTP cho xử lý bất đồng bộ: máy chủ đã tiếp nhận bài hợp lệ để Worker chấm ở tiến trình nền. Lưu ý: hàng đợi **không làm thuật toán chấm nhanh hơn** (chấm vẫn mất ~2 giây), mà tách thời gian phản hồi HTTP khỏi thời gian chấm nặng.

### Giải thích 2: Luồng xử lý 5 bước (đồng bộ / bất đồng bộ) và ý nghĩa `Ready`, `Unacked`, `autoAck = false`, `BasicAckAsync`, `BasicNackAsync`, `prefetch = 1`

```mermaid
sequenceDiagram
    autonumber
    participant Client as Client (curl / requests.http)
    participant API as Submission.Api (:5000)
    participant MQ as RabbitMQ (edusubmit.grading.jobs)
    participant Worker as Grading.Worker (W1/W2/W3)

    Note over Client,MQ: GIAI ĐOẠN ĐỒNG BỘ (< 50 ms)
    Client->>API: 1. POST /api/submissions (JSON bài nộp + priority)
    API->>API: Validate đầu vào (studentId, answerText, priority 1..3)
    API->>MQ: 2. BasicPublishAsync (JSON UTF-8, durable + Persistent)
    API-->>Client: 3. HTTP 202 Accepted + Location: /api/submissions/{id}

    Note over MQ,Worker: GIAI ĐOẠN BẤT ĐỒNG BỘ (chạy nền ~2s/bài)
    MQ->>Worker: 4. Giao thông điệp (prefetch=1, autoAck=false -> Unacked=1)
    Worker->>Worker: Chấm bài (~2s, tính điểm 3/6/8/10 theo độ dài)
    opt Nếu bật biến môi trường API_BASE_URL
        Worker->>API: PUT /api/submissions/{id}/result (score, gradedBy)
    end
    Worker->>MQ: 5. BasicAckAsync(deliveryTag) -> Broker xóa khỏi hàng đợi
```

- **`Ready`:** Số thông điệp đang xếp hàng chờ trong broker, chưa giao cho Worker nào (ví dụ khi tắt Worker ở **PT4a** → `Ready = 3`).
- **`Unacked`:** Số thông điệp đã giao cho Worker đang xử lý nhưng Worker **chưa gửi ACK** (ví dụ lúc `W1` đang chấm 30s ở **PT3a** → `Unacked = 1`).
- **`autoAck = false` & `BasicAckAsync`:** Broker chỉ xóa thông điệp khỏi hàng đợi **sau khi** Worker hoàn tất chấm bài và gọi `BasicAckAsync`. Nhờ vậy không bị mất bài nếu Worker tắt giữa chừng.
- **`BasicNackAsync`:**
  - `requeue = true` (lỗi tạm thời như `tam-thoi` ở `TaskQueueDemo`): đưa lại hàng đợi thử lại.
  - `requeue = false` (JSON hỏng như `-- hong` ở `TaskQueueDemo`): loại bỏ khỏi hàng đợi chính để tránh lặp lỗi vô hạn (*poison message*).
- **`prefetch = 1` (`BasicQosAsync(0, 1, false)`):** Giới hạn mỗi Worker chỉ nhận tối đa 1 việc chưa ACK cùng lúc, đảm bảo chia tải đều (*Fair Dispatch*) giữa `W1`, `W2`, `W3`.

### Giải thích 3: Khác biệt giữa tắt `Grading.Worker` và tắt RabbitMQ Broker; điều gì xảy ra khi Worker tắt giữa lúc đang chấm?
- **Tắt `Grading.Worker` (PT4):** `Submission.Api` vẫn hoạt động bình thường, vẫn trả `202 Accepted` cho cả 3 bài (`#1002`, `#1003`, `#1004`); bài nằm an toàn trong hàng đợi `edusubmit.grading.jobs` (`Ready = 3, Unacked = 0`). Khi bật lại Worker, cả 3 bài được chấm lần lượt và `Ready` trở về `0`.
- **Tắt RabbitMQ Broker (PT2):** Producer không thể kết nối cổng `5672` nên `POST /api/submissions` trả lỗi **`500 Internal Server Error` (`BrokerUnreachableException`)** và không lưu bản ghi ảo trong `SubmissionStore`. Do đó trong thực tế RabbitMQ cần chạy dạng cụm dự phòng (cluster/HA).
- **Tắt `Grading.Worker` giữa lúc đang chấm trước khi ACK (PT3):** Ngay khi kết nối TCP của `W1` đóng đột ngột, RabbitMQ tự động thu hồi tin từ `Unacked = 1` trả về `Ready = 1` và giao lại cho Worker khác (`W2`) kèm cờ `ea.Redelivered = true` (log in **`(GIAO LAI)`**). Cơ chế này đảm bảo **at-least-once delivery** (không mất bài) và đòi hỏi bước lưu điểm phải có tính **idempotent**.

---

## 3. Bảng minh chứng chạy đúng (`CD1`, `CD2`)

| Mã | Nội dung kiểm chứng thực tế trên máy | Kết quả thu được (khớp ảnh) | Ảnh |
| :--- | :--- | :--- | :---: |
| **CD1** | Chạy trọn bộ **4 project** cùng mã commit `5c2743fb`: `MessageSender -- 3` gửi 3 việc vào `demo.task.queue`, `TaskProcessor` xử lý và ACK (`xong=3, nack=0`); `POST /api/submissions` (`dtc241200006`, `priority: 3`) trả `202 Accepted` (`#1001`) và `Grading.Worker` chấm `score=8`, gửi `ACK` | Đạt 100% cả 4 project, 0 lỗi, có đủ đường dẫn `Lý Thị Hà - dtc241200006\Bai6` & commit `5c2743fb` | ![CD1](anh/CD1.png) |
| **CD2** | Trang quản trị RabbitMQ Management (`http://localhost:15672/#/queues`, tab `Queues and Streams`) kết hợp `docker exec edusubmit-rabbitmq rabbitmqctl list_queues` tại thư mục `Lý Thị Hà - dtc241200006\Bai6` (`5c2743fb`) | Hiển thị đủ 2 hàng đợi bền (`D`) `demo.task.queue` và `edusubmit.grading.jobs`, sau khi xử lý đều về `Ready = 0, Unacked = 0` | ![CD2](anh/CD2.png) |

---

## 4. Bảng 4 ca phá thử (`PT1` – `PT4`)

> Toàn bộ ảnh trong bảng đều chụp thật bằng `Win + Shift + S` (PNG ≤ 1 MB), hiển thị nguyên vẹn trên 1 dòng đường dẫn chứa MSSV **`Lý Thị Hà - dtc241200006\Bai6`** và mã commit ngắn **`5c2743fb`** (`git rev-parse --short HEAD`).

| Ca | Thao tác phá thử | Dự đoán trước khi chạy | Kết quả thực tế (khớp ảnh) | Giải thích | Ảnh |
| :--- | :--- | :--- | :--- | :--- | :---: |
| **PT1** | Gửi `POST /api/submissions` **thiếu `answerText`** (`{"assignmentId":101,"studentId":"dtc241200006"}`) và kiểm tra trạng thái hàng đợi | Bản gốc trên slide không kiểm tra đầu vào sẽ trả `202` làm worker lỗi kẹt `Unacked = 1`; bản đã hoàn thiện validate ở `Submission.Api` sẽ chặn ngay bằng `400 Bad Request` | API trả **`HTTP/1.1 400 Bad Request`** với thân `{"error":"answerText khong duoc de trong."}`; `rabbitmqctl list_queues` cho thấy `edusubmit.grading.jobs` giữ **`Ready = 0, Unacked = 0`**, không đẩy dữ liệu hỏng vào queue | Kiểm tra `string.IsNullOrWhiteSpace(request.AnswerText)` tại cửa vào API giúp chặn tin rác ngay từ đầu, tránh làm lỗi Worker và kẹt `Unacked = 1` (đồng thời Worker vẫn có `BasicNackAsync(..., requeue: false)` phòng hờ). | ![PT1](anh/PT1.png) |
| **PT2** | Dừng container RabbitMQ bằng `docker stop edusubmit-rabbitmq`, sau đó gửi `POST /api/submissions` | API không kết nối được cổng `5672` của RabbitMQ và trả lỗi `500 BrokerUnreachableException` | Lệnh dừng in `edusubmit-rabbitmq`; request trả **`HTTP/1.1 500 Internal Server Error`** kèm stack trace `RabbitMQ.Client.Exceptions.BrokerUnreachableException: None of the specified endpoints were reachable` tại `Submission.Api/Program.cs` | Producer phụ thuộc trực tiếp vào Broker lúc publish; khi Broker tắt thì `GetConnectionAsync`/`PublishAsync` ném `BrokerUnreachableException` và không ghi bản ghi `Processing` ảo. | ![PT2](anh/PT2.png) |
| **PT3a** | Bật `Grading.Worker` tên `W1` với `GRADING_DELAY_SECONDS=30`, gửi 1 bài nộp (`priority: 2`) và kiểm tra `rabbitmqctl list_queues` sau 2 giây | API trả `202 Accepted`; trong lúc `W1` đang chấm 30s chưa ACK, hàng đợi hiện `Ready = 0, Unacked = 1, Consumers = 1` | API trả `HTTP/1.1 202 Accepted` (`submissionId: 1005`, `priority: 2`); `rabbitmqctl list_queues` hiển thị **`edusubmit.grading.jobs  0  1  1`** (`Ready = 0, Unacked = 1, Consumers = 1`) | Với `autoAck: false`, RabbitMQ giữ thông điệp ở trạng thái `Unacked = 1` trong suốt thời gian `W1` chưa gọi `BasicAckAsync`. | ![PT3a](anh/PT3a.png) |
| **PT3b** | Tắt đột ngột `W1` (`Ctrl+C`) trước khi hết 30s (chưa ACK), kiểm tra `list_queues`, sau đó bật Worker khác (`W2`, `GRADING_DELAY_SECONDS=2`) | RabbitMQ thu hồi tin từ `Unacked = 1` về `Ready = 1` (`Consumers = 0`); bật `W2` sẽ nhận lại kèm **`(GIAO LAI)`**, chấm xong và gửi `ACK` | `list_queues` ngay sau khi tắt `W1` hiển thị **`edusubmit.grading.jobs  1  0  0`** (`Ready = 1`); bật `W2` in **`[W2] Nhan submission #1006 \| sv=dtc241200006 \| assignment=101 \| priority=2 (GIAO LAI) -> dang cham (2s)...`** và **`[W2] Da cham submission 1006: score=8, student=dtc241200006, priority=2 -> ACK (tong=1)`** | Khi kênh TCP của `W1` đóng đột ngột trước khi ACK, RabbitMQ lập tức đưa tin quay lại `Ready` và giao lại cho `W2` với cờ `ea.Redelivered = true`, đảm bảo không mất bài nộp (*at-least-once*). | ![PT3b](anh/PT3b.png) |
| **PT4a** | **Tắt toàn bộ `Grading.Worker`**, gửi liên tiếp **3 bài nộp** (`priority: 1, 2, 3`) qua `POST /api/submissions`, sau đó kiểm tra `list_queues` | Cả 3 bài đều trả `202 Accepted`; RabbitMQ giữ nguyên **`Ready = 3, Unacked = 0, Consumers = 0`** | Cả 3 request (`#1002`, `#1003`, `#1004`) đều trả **`HTTP/1.1 202 Accepted`** (`status: "Processing"`); `rabbitmqctl list_queues` hiển thị **`edusubmit.grading.jobs  3  0  0`** (`Ready = 3, Unacked = 0, Consumers = 0`) | Hàng đợi bền (`durable: true`) và thông điệp bền (`Persistent: true`) đóng vai trò bộ đệm tách rời API và Worker: dịch vụ chấm tạm tắt không làm gián đoạn việc nộp bài. | ![PT4a](anh/PT4a.png) |
| **PT4b** | **Bật lại `Grading.Worker W1`** ngay sau bước PT4a để xử lý 3 bài tồn, sau đó kiểm tra lại `list_queues` | `W1` lần lượt chấm hết 3 bài `#1002`, `#1003`, `#1004` rồi ACK; hàng đợi về **`Ready = 0, Unacked = 0`** | `W1` chấm đủ cả 3 bài (`#1002` `score=6`, `#1003` `score=6`, `#1004` `score=6`, tổng kết `da cham=3, nack=0`); `rabbitmqctl list_queues` trở về **`edusubmit.grading.jobs  0  0  0`** | Khi Worker khởi động lại, RabbitMQ tự động phân phối tuần tự toàn bộ bài tồn trong hàng đợi giúp hệ thống tự phục hồi hoàn toàn. | ![PT4b](anh/PT4b.png) |

---

## 5. Bài tập nâng cao (BT1, BT2, BT3, BT4) & Phân tích chọn tác vụ (Phần 1)

### 5.1. Chọn việc đưa vào hàng đợi trong EduSubmit (Slide 10–11)

| Tác vụ | Tốn thời gian? | Bên xử lý có thể tắt? | Hấp thụ tải đột biến? | Cần kết quả ngay? | Kiến trúc chọn |
| :--- | :---: | :---: | :---: | :---: | :--- |
| **A. Xem danh sách bài tập** | Không | Không | Không | **Có** | **REST / GraphQL** |
| **B. Chấm bài tự động** (2s – 2 phút) | **Có** | **Có** | **Có** (23:59) | Không | **Hàng đợi (RabbitMQ)** |
| **C. Gửi email báo điểm cho 300 SV** | **Có** | **Có** (mail server) | **Có** | Không | **Hàng đợi (RabbitMQ)** |
| **D. Đăng nhập & cấp token** | Không | Không | Không | **Có** | **REST** |

### 5.2. BT1 – Bổ sung `Priority` (1..3) và kiểm tra `400 Bad Request`
- Thêm `int Priority = 1` ở **cuối** `SubmitAssignmentRequest` và `GradingJobMessage` (`EduSubmit.Contracts/Messages.cs`) để giữ tương thích ngược với client cũ.
- `Submission.Api` kiểm tra `1 <= Priority <= 3`: hợp lệ trả `202 Accepted` và Worker in rõ `priority=...` (như `#1001 priority=3` ở `CD1.png`); sai (Ca 5 `priority = 9` trong `requests.http`) trả ngay **`400 Bad Request`** với `{"error":"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."}`.
- Trong `TaskQueueDemo` (**Luyện tập PI 6.2**): `MessageSender -- 3 gap 3` gửi ưu tiên 3 và `TaskProcessor` rút delay từ `2s` xuống `1s`.

### 5.3. BT2 – Chia tải 10 bài cho 3 `Grading.Worker` (`W1`, `W2`, `W3`)
Với `BasicQosAsync(0, 1, false)` (`prefetch = 1`), 3 Worker cùng nghe `edusubmit.grading.jobs` chia đều 10 bài theo mô hình **Competing Consumers**:

| Worker | `PrefetchCount` | Số bài chấm (tổng 10 bài) | Đặc điểm phân tải |
| :--- | :---: | :---: | :--- |
| `W1` | `1` | **3 bài** | Nhận ngay khi hoàn thành & ACK bài trước |
| `W2` | `1` | **3 bài** | Không bị dồn tải nhờ `prefetch = 1` |
| `W3` | `1` | **4 bài** | Mỗi bài chỉ chấm đúng 1 lần (0 trùng lặp) |
| **Tổng** | — | **10/10 bài** | Giảm tổng thời gian từ ~20s (1 worker) xuống ~8s (3 worker) |

### 5.4. BT3 – Tắt Worker giữa chừng trước khi ACK
- Đã kiểm chứng trực tiếp bằng cặp ảnh **`PT3a.png`** (`Unacked = 1`) và **`PT3b.png`** (`Ready = 1` → `W2` nhận `#1006 (GIAO LAI)` và chấm `score=8` → `ACK`).

### 5.5. BT4 – `Notification.Worker` nghe chung hàng đợi & Giải pháp Fanout Exchange (Bài 7)
- Đã cài đặt project `src/Notification.Worker` lắng nghe chung hàng đợi `edusubmit.grading.jobs`. Khi chạy song song với `Grading.Worker`, do cơ chế **Competing Consumers** (1 tin nhắn chỉ giao cho 1 consumer), `Notification.Worker` sẽ lấy mất một phần bài nộp khiến các bài đó không bao giờ được `Grading.Worker` chấm và kẹt mãi ở trạng thái `Processing`.
- **Giải pháp đúng (Bài 7):** `Submission.Api` phát thông điệp vào một **Fanout Exchange** (`edusubmit.submissions.fanout`) để nhân bản tin sang **2 hàng đợi độc lập**: `edusubmit.grading.jobs` (cho `Grading.Worker`) và `edusubmit.notification.jobs` (cho `Notification.Worker`).

---

## 6. Ôn tập cuối chương, Thảo luận & Bảng Phá thử mở rộng `TaskQueueDemo`

### 6.1. So sánh 3 cơ chế giao tiếp nội bộ (Slide 64) & Worker báo kết quả (Slide 63)

| Tiêu chí | REST nội bộ (Bài 2) | gRPC (Bài 5) | Hàng đợi – RabbitMQ (Bài 6) |
| :--- | :--- | :--- | :--- |
| **Kiểu MEP** | Yêu cầu–phản hồi (HTTP/JSON) | Yêu cầu–phản hồi, streaming (HTTP/2 + Protobuf) | Bất đồng bộ qua hàng đợi (AMQP) |
| **Người gọi chờ?** | Có | Có | **Không** (`202 Accepted`) |
| **Bên nhận tắt** | Lỗi ngay | Lỗi ngay (`Unavailable`) | **Việc nằm chờ** trong hàng đợi |
| **Mở rộng (Scale)** | Cần Load Balancer | Cần Load Balancer | **Thêm Worker là xong** |
| **Mức tách rời** | Thấp | Thấp (chung `.proto`) | **Cao** (chỉ chung tên queue + contract) |
| **Độ phức tạp vận hành** | Thấp | Trung bình | Cao hơn (vận hành thêm broker RabbitMQ) |
| **EduSubmit thắng ở** | Xem bài tập, đăng nhập | Hỏi dịch vụ chấm nhanh đồng bộ | **Chấm bài tự động, gửi email hàng loạt** |

- **Worker báo kết quả (Thảo luận 1):** Gọi `PUT /api/submissions/{id}/result` (đã hỗ trợ sẵn trong `Submission.Api` và bật bằng biến `API_BASE_URL` ở `Grading.Worker`) đơn giản cho Bài 6 nhưng phụ thuộc địa chỉ API; phát sự kiện `SubmissionGraded` qua **Fanout Exchange** (Bài 7) tách rời cao hơn và thêm bên nhận mới không cần sửa Worker.
- **Hàng nghìn bài tồn lúc 23:59 (Thảo luận 2):** Ưu tiên mở rộng ngang (bật thêm `Grading.Worker` với `prefetch=1`) + tách ưu tiên (`priority=3` cho bài thi khẩn); không dùng `x-max-length` drop bỏ bài nộp sinh viên mà kết hợp lưu DB (Outbox) + autoscale Worker.
- **Tóm tắt Ôn tập (Câu 1, 4, 6, 8, 9, 10):** MEP hàng đợi tách rời thời gian/không gian (khác RPC ghép chặt thời gian); khắc phục 3 hạn chế đồng bộ (độ trễ nối chuỗi, lỗi lan truyền khi dịch vụ tắt, nghẽn tải đột biến); `autoAck: false` + `ACK` đảm bảo *at-least-once* (khác *exactly-once* cần chống trùng/idempotent).

### 6.2. Bảng Phá thử mở rộng cho `TaskQueueDemo` (Slide 42)

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
| :--- | :--- | :--- | :--- |
| Đặt `autoAck: true`, tắt worker khi đang xử lý | Tin nhắn bị mất | Thông điệp **MẤT** | Broker xóa ngay khi vừa truyền qua mạng |
| Quên gọi `BasicAckAsync` | `Unacked` kẹt mãi | `Unacked` tăng bằng `prefetch` rồi đứng yên; tắt worker → về `Ready` | Broker giữ ở `Unacked` chờ ACK cho đến khi kết nối đóng |
| Bên nhận gõ sai tên hàng đợi | Không nhận được tin | Không lỗi; trên `15672` xuất hiện 2 hàng đợi khác nhau | `QueueDeclareAsync` tự tạo queue mới nếu chưa tồn tại |
| Khai báo lại `durable: false` | Xung đột thuộc tính queue | Ném lỗi `406 PRECONDITION_FAILED` | Queue cùng tên bắt buộc trùng khớp mọi thuộc tính |
| `docker restart` broker | Tin bền còn, tin thường mất | Tin `Persistent = true` trên queue `durable` còn nguyên | Chỉ thông điệp bền ghi xuống đĩa |
| Tắt RabbitMQ rồi chạy `MessageSender` | Không kết nối được broker | `BrokerUnreachableException` | Không có broker đang lắng nghe ở cổng `5672` |

### 6.3. Hướng dẫn chạy nhanh & kiểm thử `requests.http`
1. **Khởi động RabbitMQ:** `docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management`
2. **Chạy `TaskQueueDemo`:** `dotnet run --project TaskQueueDemo/src/TaskProcessor` và `dotnet run --project TaskQueueDemo/src/MessageSender -- 5` (thử thêm `-- 3 gap 3`, `-- 1 tam-thoi`, `-- hong`).
3. **Chạy `AsyncQueueSubmissionSystem`:** `dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api` và `dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker`.
4. **Kiểm thử HTTP:** Mở [`AsyncQueueSubmissionSystem/requests.http`](AsyncQueueSubmissionSystem/requests.http) gồm **12 ca kiểm thử** (mỗi ca đều có dòng `# Mong đợi: ...`) và bấm **Send Request**.

---

## 7. Ảnh minh chứng bổ sung (lưu đối chiếu thêm từ VS Code REST Client & `TaskQueueDemo`)

### 7.1. Ảnh chạy thử `TaskQueueDemo` (Slide 35 & PI 6.2)
- `demo.task.queue` đạt `Ready = 5` khi tắt `TaskProcessor`: ![TaskQueueDemo Ready = 5](./Screenshot%202026-12-17%20103830.png)
- Luyện tập PI 6.2 (`MessageSender -- 3 gap 3` → xử lý 1s): ![TaskQueueDemo uu tien 3](./Screenshot%202026-12-17%20104129.png)
- Đủ 3 nhánh ACK/NACK (`tam-thoi` → `(GIAO LAI)` → `ACK`; `-- hong` → `NACK requeue=false`): ![TaskQueueDemo 3 nhanh ACK NACK](./Screenshot%202026-12-17%20104254.png)

### 7.2. Ảnh chạy thử bổ sung bằng VS Code REST Client (`requests.http`)
- Chạy đúng `CD1` & `CD2` trên VS Code: ![CD1 VSCode](anh/CD1_vscode.png) ![CD2 VSCode](anh/CD2_vscode.png)
- Phá thử `PT1`–`PT4` trên VS Code: ![PT1 VSCode](anh/PT1_vscode.png) ![PT2 VSCode](anh/PT2_vscode.png) ![PT3a VSCode](anh/PT3a_vscode.png) ![PT3b VSCode](anh/PT3b_vscode.png) ![PT4a VSCode](anh/PT4a_vscode.png) ![PT4b VSCode](anh/PT4b_vscode.png)
