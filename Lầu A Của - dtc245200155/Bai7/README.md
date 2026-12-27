# Bài 7 – Kiến trúc hướng sự kiện (Event-Driven) và Publish/Subscribe với RabbitMQ

## 1. Thông tin sinh viên

- **Họ và tên:** Lầu A Của
- **MSSV:** `dtc245200155`
- **4 số cuối MSSV:** `0155`
- **Mã bài nộp bắt đầu:** `15501` (`SubmissionIdBase = 15500`)
- **RabbitMQ container / hostname:** `edusubmit-rabbitmq` / `rmq-dtc245200155` (`rabbit@rmq-dtc245200155`)
- **Mã commit kiểm thử (`git rev-parse --short HEAD`):** `dceb7f16`
- **Thư mục nộp bài:** `Lầu A Của - dtc245200155/Bai7/`

---

## 2. Mục tiêu

1. Làm chủ mô hình **Publish/Subscribe** với **RabbitMQ Topic Exchange**, routing key và wildcard (`*`, `#`) thông qua solution `PubSubDemo`.
2. Cài đặt cơ chế chống xử lý trùng lặp (**Idempotency**) bằng `ConcurrentDictionary<string, byte>` và kiểm chứng tương thích ngược sự kiện (`v1.0` ↔ `v2.0`).
3. Xây dựng hoàn chỉnh hệ thống **EduSubmit 7.3** (`EventDrivenNotificationSystem`) theo kiến trúc hướng sự kiện kết hợp:
   - **Work Queue** (`edusubmit.grading.jobs`): `Submission.Api` → `Grading.Worker`.
   - **Topic Exchange Pub/Sub** (`edusubmit.submission.events`): `Grading.Worker` phát `submission.graded` (và `Submission.Api` phát `submission.received` cho BT1).
   - **Real-time Push (SignalR)**: `Notification.Api` nhận sự kiện từ RabbitMQ, lưu `NotificationStore`, ghi `notifications.jsonl` (BT3) và đẩy `SubmissionGraded` theo nhóm `submission:{submissionId}` tới `Submission.RealtimeClient`.
4. Thực hiện đầy đủ 4 ca phá thử **PT1–PT4**, phân tích nguyên nhân, chụp ảnh minh chứng thực tế và khôi phục mã nguồn sạch 0 lỗi.
5. Hoàn thành bài tập cộng điểm **BT1 (`Analytics.Worker`)** và **BT3 (`notifications.jsonl`)**.

---

## 3. Công nghệ sử dụng

| Thành phần | Phiên bản thực tế | Vai trò |
|---|---|---|
| Hệ điều hành & IDE | Windows · PowerShell · Visual Studio Code + REST Client | Môi trường phát triển & kiểm thử |
| .NET SDK | **10.0.402** | Biên dịch & chạy ứng dụng C# / ASP.NET Core |
| Docker & RabbitMQ | Docker **29.9.1** · `rabbitmq:3-management` (**v3.13.7**) | Message Broker + Management UI (`5672` / `15672`) |
| RabbitMQ Client | `RabbitMQ.Client` **7.2.2** | Giao tiếp AMQP bất đồng bộ |
| SignalR Client | `Microsoft.AspNetCore.SignalR.Client` **10.0.15** | Nhận thông báo thời gian thực tại Console Client |

---

## 4. Kiến trúc `PubSubDemo`

```mermaid
flowchart LR
    PUB["EventPublisher\n(EventPublisher-dtc245200155)"] -->|"5 sự kiện JSON\norder.* / user.*"| EX{{"Topic Exchange\ndemo.events\n(Durable)"}}
    EX -->|"bind: order.*"| Q1[("Queue exclusive\n(3 sự kiện)")] --> S1["EventSubscriber\norder.*"]
    EX -->|"bind: user.*"| Q2[("Queue exclusive\n(2 sự kiện)")] --> S2["EventSubscriber\nuser.*"]
    EX -->|"bind: #"| Q3[("Queue exclusive\n(5 sự kiện)")] --> S3["EventSubscriber\n#"]
```

- Mỗi Subscriber tự tạo một hàng đợi riêng tạm thời (`exclusive = true, autoDelete = true`) và bind theo pattern vào Topic Exchange `demo.events`.
- Một sự kiện phát vào `demo.events` được nhân bản tới **tất cả** hàng đợi có binding pattern khớp routing key.

---

## 5. Kiến trúc `EduSubmit 7.3` (`EventDrivenNotificationSystem`)

```mermaid
flowchart LR
    C["Submission.RealtimeClient\n(dtc245200155)"] -->|"1. POST /api/submissions\n(:5200)"| API["Submission.Api\n(:5200)"]
    API -->|"2. 202 Accepted\n(#15501, Processing)"| C
    API -->|"3. GradingJobMessage"| QJ[("edusubmit.grading.jobs\n(Durable Queue)")]
    API -.->|"BT1: submission.received"| EX{{"Topic Exchange\nedusubmit.submission.events"}}
    QJ -->|"4. Consume & chấm 2s"| W["Grading.Worker\n(Grading.Worker-dtc245200155)"]
    W -->|"5. Publish submission.graded\n(trước khi ACK)"| EX
    EX -->|"bind: submission.graded"| QN[("edusubmit.notifications.\nsubmission-graded")] --> NOTI["Notification.Api\n(:5300 + SignalR + jsonl)"]
    EX -.->|"BT1: submission.received\n& submission.graded"| QA[("edusubmit.analytics.\nsubmission-events")] -.-> ANA["Analytics.Worker\n(BT1)"]
    NOTI -->|"6. SignalR SubmissionGraded\nnhóm submission:{id}"| C
```

- **Tách rời hoàn toàn (Loose Coupling):** `Submission.Api` và `Grading.Worker` không gọi HTTP trực tiếp sang `Notification.Api` và không cần biết có bao nhiêu dịch vụ đang nghe sự kiện. Nhờ vậy có thể gắn thêm `Analytics.Worker` (BT1) mà **không cần sửa** `Grading.Worker` hay `Notification.Api`.

---

## 6. Cấu trúc thư mục

```text
Lầu A Của - dtc245200155/Bai7/
├── .gitignore
├── nuget.config
├── README.md
├── anh/
│   ├── B1.png ... B7.png
│   └── PT1.png, PT2a.png, PT2b.png, PT3.png, PT4a.png, PT4b.png
├── PubSubDemo/
│   ├── .gitignore
│   ├── PubSubDemo.slnx
│   └── src/
│       ├── EventContracts/             # StudentInfo.cs, EventContracts.cs
│       ├── EventPublisher/             # Program.cs (default, dup, v2, custom)
│       └── EventSubscriber/            # Program.cs (exclusive queue, ACK/NACK, TryAdd)
└── EventDrivenNotificationSystem/
    ├── .gitignore
    ├── EventDrivenNotificationSystem.slnx
    ├── requests.http                   # Đủ 8 ca kiểm thử REST Client
    └── src/
        ├── EduSubmit.Contracts/        # StudentInfo.cs (base 15500 -> 15501), Messages.cs
        ├── Submission.Api/             # Cổng 5200
        ├── Grading.Worker/             # Chấm 2s, phát submission.graded trước ACK
        ├── Notification.Api/           # Cổng 5300, SignalR /hubs/submissions, BT3 jsonl
        ├── Submission.RealtimeClient/  # Kết nối SignalR + POST + WatchSubmission
        └── Analytics.Worker/           # BT1 cộng điểm: đếm received & graded
```

---

## 7. Cách cài đặt và chạy RabbitMQ

Tắt container cũ (nếu có) và khởi chạy RabbitMQ với hostname mang đúng MSSV `dtc245200155`:

```powershell
docker rm -f edusubmit-rabbitmq
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200155 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Truy cập `http://localhost:15672` (`guest` / `guest`) và xác nhận node hiển thị **`rabbit@rmq-dtc245200155`**.

---

## 8. Cách build toàn bộ dự án

```powershell
# Solution 1: PubSubDemo (0 Warning, 0 Error)
cd "D:\CNTTK23E\Lầu A Của - dtc245200155\Bai7\PubSubDemo"
dotnet build PubSubDemo.slnx

# Solution 2: EventDrivenNotificationSystem (0 Warning, 0 Error)
cd "D:\CNTTK23E\Lầu A Của - dtc245200155\Bai7\EventDrivenNotificationSystem"
dotnet build EventDrivenNotificationSystem.slnx
```

---

## 9. Cách chạy từng project

### 9.1. Chạy `PubSubDemo` (4 terminal)
```powershell
cd "D:\CNTTK23E\Lầu A Của - dtc245200155\Bai7\PubSubDemo"
# Terminal 1:
dotnet run --project src/EventSubscriber -- "order.*"
# Terminal 2:
dotnet run --project src/EventSubscriber -- "user.*"
# Terminal 3:
dotnet run --project src/EventSubscriber -- "#"
# Terminal 4 (chạy các chế độ phát):
dotnet run --project src/EventPublisher
dotnet run --project src/EventPublisher -- dup
dotnet run --project src/EventPublisher -- v2
dotnet run --project src/EventPublisher -- order.created 3
dotnet run --project src/EventPublisher -- order.created.v2
```

### 9.2. Chạy `EduSubmit 7.3` (`EventDrivenNotificationSystem`)
```powershell
cd "D:\CNTTK23E\Lầu A Của - dtc245200155\Bai7\EventDrivenNotificationSystem"
# Terminal 1 – Submission.Api (cổng 5200):
dotnet run --project src/Submission.Api --urls http://localhost:5200
# Terminal 2 – Notification.Api (cổng 5300):
dotnet run --project src/Notification.Api --urls http://localhost:5300
# Terminal 3 – Grading.Worker:
dotnet run --project src/Grading.Worker
# Terminal 4 – Analytics.Worker (BT1 cộng điểm):
dotnet run --project src/Analytics.Worker
# Terminal 5 – Submission.RealtimeClient:
dotnet run --project src/Submission.RealtimeClient
```

---

## 10. Danh sách các ca kiểm thử & Kết quả thực tế

### 10.1. Kiểm thử `PubSubDemo`
| Bước | Nội dung kiểm thử | Kết quả thực tế |
|---|---|---|
| Bước 3 | Khai báo lại `demo.events` thành `direct` thay vì `topic` | RabbitMQ trả lỗi **`406 PRECONDITION_FAILED`**; khôi phục `topic` thành công |
| Bước 4 | Phát 5 sự kiện khi chưa có Subscriber/queue | Không có queue nào giữ tin → sự kiện bị hủy ngay vì Exchange chỉ định tuyến, không lưu tin |
| Bước 5 | Chạy 3 Subscriber `--bind-only` (`Consumers = 0`), phát 5 sự kiện | Hàng đợi giữ đúng: `order.* = 3`, `user.* = 2`, `# = 5` (`Consumers = 0`) |
| Bước 6 | Chạy 4 terminal đồng thời (`order.*`, `user.*`, `#`, Publisher) | `order.*` nhận **3**, `user.*` nhận **2**, `#` nhận **5**; cùng `EventId` (chứa `0155`) xuất hiện ở các Subscriber khớp; đủ **3 bindings** trên `demo.events` |
| Bước 7 | `dup`, `v2`, `order.created 3`, 2 Subscriber dùng chung queue exclusive | `dup` bỏ qua lần 2 & vẫn ACK; `v2` (có thêm `Priority`) deserialize sạch không lỗi; `order.created 3` nhận đủ 3 tin; queue exclusive trùng tên báo **`405 RESOURCE_LOCKED`** |

### 10.2. Kiểm thử 8 ca REST Client (`EventDrivenNotificationSystem/requests.http`)
| Ca | Yêu cầu | Kết quả mong đợi | Kết quả thực tế |
|:---:|---|---|---|
| **1** | `GET http://localhost:5200/` | `200` | **`200 OK`** (`service: Submission.Api`, `mssv: dtc245200155`) |
| **2** | `GET http://localhost:5300/` | `200`, có MSSV | **`200 OK`** (`service: Notification.Api`, `mssv: dtc245200155`) |
| **3** | `POST http://localhost:5200/api/submissions` | `202 Processing` | **`202 Accepted`**, `submissionId = 15501`, `status = Processing` |
| **4** | `GET http://localhost:5200/api/submissions/15501` | `200 Processing` | **`200 OK`**, `status = Processing` |
| **5** | `GET http://localhost:5300/api/submissions/15501/notifications` (sau ~2s) | `200 Graded + Score` | **`200 OK`**, `submissionId = 15501`, `studentId = dtc245200155`, `status = Graded`, **`score = 10`** (độ dài ≥ 80 ký tự) |
| **6** | `GET http://localhost:5300/api/submissions/15599/notifications` | `404` | **`404 Not Found`** |
| **7** | `GET http://localhost:5200/api/submissions/99999` | `404` | **`404 Not Found`** |
| **8** | `POST http://localhost:5200/api/submissions` (JSON lỗi) | `400` | **`400 Bad Request`** (`INVALID_JSON`) |

- Kiểm tra bổ sung SignalR: `POST http://localhost:5300/hubs/submissions/negotiate?negotiateVersion=1` → **`200 OK`**; `Submission.RealtimeClient` nộp bài `#15502` và nhận sự kiện `SubmissionGraded` qua SignalR với `Score = 10/10`.

---

## 11. Các ảnh minh chứng thực tế (`B1` – `B7`)

### B1 – RabbitMQ container `edusubmit-rabbitmq` & hostname `rabbit@rmq-dtc245200155`
![B1 - RabbitMQ hostname dtc245200155](anh/B1.png)

### B2 – PubSubDemo: 4 terminal chạy đồng thời (`order.* = 3`, `user.* = 2`, `# = 5`)
![B2 - PubSubDemo 4 terminals](anh/B2.png)

### B3 – RabbitMQ Exchanges → `demo.events` → 3 Bindings
![B3 - demo.events bindings](anh/B3.png)

### B4 – EduSubmit 7.3: 4 tiến trình chạy đồng thời & `Submission.RealtimeClient` nhận SignalR
![B4 - EduSubmit 7.3 SignalR](anh/B4.png)

### B5 – RabbitMQ Connections mang MSSV `dtc245200155` trên `rabbit@rmq-dtc245200155`
![B5 - RabbitMQ Connections](anh/B5.png)

### B6 – Kết quả kiểm thử đủ 8 ca `requests.http` (Ca 5 `#15501`, `Graded`, `score = 10`)
![B6 - 8 ca requests.http](anh/B6.png)

### B7 – Bài cộng điểm BT1: `Analytics.Worker-dtc245200155` nhận đủ `submission.received` & `submission.graded`
![B7 - Analytics.Worker BT1](anh/B7.png)

---

## 12. Phần phá thử (`PT1` – `PT4`) và giải thích nguyên nhân

| Ca | Dự đoán trước khi chạy | Thao tác thực hiện | Kết quả thực tế | Giải thích nguyên nhân | Ảnh |
|---|---|---|---|---|---|
| **PT1** (Wildcard `*` vs `#`) | Chỉ `order.#` nhận được `order.created.v2`; `order.*` không nhận được | Bật 2 Subscriber `order.*` và `order.#`, phát routing key `order.created.v2` | `order.*`: **0 tin**; `order.#`: **1 tin** (`order.created.v2`, `EventId` chứa `0155`) | Trong Topic Exchange, dấu `*` chỉ khớp **đúng 1 từ** giữa các dấu chấm, còn `#` khớp **0 hoặc nhiều từ**. Routing key `order.created.v2` có 2 từ sau `order.` nên chỉ khớp `order.#`. | ![PT1](anh/PT1.png) |
| **PT2a** (`Notification.Api` tắt) | Hàng đợi bền `edusubmit.notifications.submission-graded` giữ lại 2 sự kiện (`Ready = 2`) | Tắt `Notification.Api`, gửi Ca 3 hai lần (`#15503`, `#15504`), đợi Worker chấm xong | `edusubmit.notifications.submission-graded`: **`Ready = 2, Unacked = 0, Consumers = 0, Durable = True`** | Exchange không tự lưu tin, nhưng vì `Notification.Api` đã khai báo **hàng đợi bền (`durable = true, autoDelete = false`)** và bind sẵn vào `edusubmit.submission.events` từ trước nên RabbitMQ vẫn lưu an toàn 2 sự kiện chờ Consumer bật lại. | ![PT2a](anh/PT2a.png) |
| **PT2b** (Bật lại `Notification.Api`) | `Notification.Api` tự nhận và xử lý hết 2 sự kiện đang chờ, queue về `Ready = 0` | Bật lại `Notification.Api`, kiểm tra queue và gọi `GET /notifications` cho `#15503`, `#15504` | Queue về **`Ready = 0, Consumers = 1`**; cả `#15503` và `#15504` trả **`200 Graded (score = 10)`** | Ngay khi `Notification.Api` kết nối lại vào hàng đợi bền, RabbitMQ giao tuần tự toàn bộ sự kiện tồn đọng để hệ thống tự phục hồi không mất dữ liệu. | ![PT2b](anh/PT2b.png) |
| **PT3** (Sai routing key) | Worker vẫn chấm & phát tin, nhưng `Notification.Api` không nhận được → Client hết thời gian chờ 15s | Sửa tạm routing key trong `Grading.Worker` thành `submission.grade`, chạy lại Worker và Client (`#15505`) | Worker in `Da phat [submission.grade]`; `Submission.RealtimeClient` in **`[TIMEOUT] Het thoi gian cho 15 giay`** cho `#15505`. Sau đó đã khôi phục lại `submission.graded` và build lại 0 lỗi | Binding của `Notification.Api` chỉ nghe `submission.graded`. Khi Worker phát sai 1 ký tự (`submission.grade`), Topic Exchange không tìm thấy binding nào khớp nên **hủy tin im lặng (unroutable)** mà không báo lỗi cho Worker. | ![PT3](anh/PT3.png) |
| **PT4a** (Có chống trùng `TryAdd`) | Cùng `EventId` gửi 2 lần → xử lý lần 1, bỏ qua lần 2 và vẫn ACK | Chạy `EventSubscriber "order.*"` và phát `EventPublisher -- dup` | Lần 1: `#1 Nhan [order.created]`; Lần 2: **`[BO QUA TRUNG] ... -> van ACK`** (xử lý đúng 1 lần) | `ConcurrentDictionary.TryAdd(evt.EventId, 0)` trả `false` khi `EventId` đã tồn tại, giúp Consumer có tính lũy đẳng (**idempotent**) và vẫn ACK để xóa tin khỏi hàng đợi. | ![PT4a](anh/PT4a.png) |
| **PT4b** (Comment `TryAdd`) | Không có cơ chế chống trùng → cùng `EventId` bị xử lý trùng 2 lần | Comment tạm khối `TryAdd` trong `EventSubscriber`, build lại, phát `dup` lần nữa | Cùng 1 `EventId` bị xử lý **2 lần** (`#1` và `#2`). Sau đó đã khôi phục lại khối `TryAdd` và build sạch `PubSubDemo.slnx` | Trong hệ phân tán (at-least-once delivery), thông điệp có thể bị gửi trùng; nếu Consumer không kiểm tra `EventId` thì nghiệp vụ sẽ bị thực thi lặp lại (gửi trùng email/tính trùng điểm). | ![PT4b](anh/PT4b.png) |

---

## 13. Giải thích các lỗi thường gặp đã kiểm chứng

1. **`406 PRECONDITION_FAILED` (Bước 3 `PubSubDemo`):** Xảy ra khi khai báo lại một exchange đã tồn tại (`demo.events`) với thuộc tính khác (`direct` thay vì `topic`). RabbitMQ không cho phép tự đổi loại exchange đang có.
2. **`405 RESOURCE_LOCKED` (Bước 7 `PubSubDemo`):** Xảy ra khi hai Subscriber khác kết nối cùng truy cập một hàng đợi được khai báo `exclusive = true`. Hàng đợi exclusive chỉ thuộc về duy nhất 1 kết nối đã tạo ra nó.
3. **Mất sự kiện khi phát trước khi có binding (Bước 4 `PubSubDemo` & Bước 5 `EduSubmit`):** Exchange chỉ là bộ định tuyến không lưu trữ; nếu tại thời điểm publish chưa có queue nào bind khớp routing key thì thông điệp bị hủy ngay.
4. **Khác biệt giữa hàng đợi bền và Exchange:** Hàng đợi bền (`durable = true, autoDelete = false`) tiếp tục tồn tại và lưu tin khi Consumer tắt (PT2a/b), còn Exchange chỉ định tuyến tại thời điểm tin đến.

---

## 14. Bài tập cộng điểm đã hoàn thành

### 14.1. BT1 – `Analytics.Worker` (Thống kê sự kiện)
- Đã bổ sung `SubmissionReceivedRoutingKey = "submission.received"`, `AnalyticsQueue = "edusubmit.analytics.submission-events"` và record `SubmissionReceivedEvent` trong `EduSubmit.Contracts`.
- `Submission.Api` phát thêm `submission.received` lên `edusubmit.submission.events` sau khi đẩy job.
- `Analytics.Worker` (`ClientProvidedName = Analytics.Worker-dtc245200155`) bind cả `submission.received` và `submission.graded`, đếm tổng bài nhận và tổng bài chấm **mà không phải sửa** `Grading.Worker` hay `Notification.Api` (xem ảnh **`B7.png`**).

### 14.2. BT3 – Ghi nhật ký sự kiện `notifications.jsonl` trong `Notification.Api`
- `RabbitMqGradedEventSubscriber` ghi mỗi thông báo dưới dạng một dòng JSON vào `notifications.jsonl` bằng `File.AppendAllTextAsync`.
- Đã kiểm chứng thực tế file `notifications.jsonl` sinh ra và ghi đầy đủ sự kiện cho `#15501`, `#15502`, `#15503`, `#15504`.
- Nếu ghi file thất bại, gọi **`BasicNackAsync(requeue: false)`** thay vì `requeue: true`: vì lỗi ghi file cục bộ (đĩa đầy, thiếu quyền ghi, đường dẫn không hợp lệ) là lỗi hạ tầng kéo dài — nếu đặt `requeue = true`, thông điệp sẽ bị RabbitMQ giao lại liên tục hàng nghìn lần mỗi giây gây quá tải CPU/log (**infinite redelivery loop**) và làm nghẽn toàn bộ hàng đợi.

---

## 15. Kết luận

Toàn bộ Bài thực hành số 7 (`PubSubDemo` 3 project, `EventDrivenNotificationSystem` 5 project + `Analytics.Worker` BT1 + `notifications.jsonl` BT3, `requests.http` 8 ca, 4 ca phá thử `PT1`–`PT4`, 13 ảnh minh chứng thực tế) đã hoàn thiện đúng MSSV `dtc245200155`, biên dịch **0 Warning, 0 Error** và kiểm thử thực tế 100% thành công trên RabbitMQ `rabbit@rmq-dtc245200155`.
