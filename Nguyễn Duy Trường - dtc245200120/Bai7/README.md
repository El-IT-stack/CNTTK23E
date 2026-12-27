# Bài 7 – Kiến trúc hướng sự kiện (Event-driven) và Pub/Sub với RabbitMQ

**Họ và tên:** Nguyễn Duy Trường  
**MSSV:** `dtc245200120`  
**Nhánh Git:** `bai7-dtc245200120`  
**Thư mục bài nộp:** `Nguyễn Duy Trường - dtc245200120/Bai7/`  
**Học phần:** Phát triển ứng dụng phân tán – TS. Dương Thu Mây

---

## 1. Thông tin định danh sinh viên & Môi trường thực thi

| Hạng mục | Giá trị thực tế |
| --- | --- |
| MSSV (`StudentInfo.Mssv`) | `dtc245200120` (chữ thường ở cả hai solution) |
| Tiền tố mã sự kiện (`EventId`) | `EVT-0120-<6 ký tự hex>` |
| Mã bài nộp đầu tiên (`SubmissionId`) | `12001` (`SubmissionIdBase = 120 * 100 = 12000`) |
| RabbitMQ Hostname / Cluster name | `rabbit@rmq-dtc245200120` |
| RabbitMQ `ClientProvidedName` | `EventPublisher-dtc245200120`, `EventSubscriber-{pattern}-dtc245200120`, `Submission.Api-dtc245200120`, `Grading.Worker-dtc245200120`, `Notification.Api-dtc245200120`, `Analytics.Worker-dtc245200120` |
| .NET SDK | `10.0.403` |
| Gói NuGet | `RabbitMQ.Client` `7.2.2`, `Microsoft.AspNetCore.SignalR.Client` `10.0.15` |
| RabbitMQ Broker | RabbitMQ `4.4.2` / Erlang OTP `29.2` (`localhost:5672`, Management UI `http://localhost:15672`, tài khoản `guest`/`guest`) |

> **Ghi chú trung thực về môi trường chạy RabbitMQ:** Trên máy Windows 11 Home dùng để thực hiện bài, tính năng ảo hóa `VirtualMachinePlatform` / WSL2 chưa được bật trong firmware nên Docker Desktop không thể khởi động Linux container. Vì vậy toàn bộ kết quả chạy và ảnh minh chứng được thực thi trực tiếp trên **RabbitMQ Server `4.4.2` + Erlang OTP `29.2` native trên Windows** (cùng giao thức AMQP `5672` và Management UI `15672`), đồng thời cấu hình cluster name thành `rabbit@rmq-dtc245200120` qua `rabbitmqctl.bat set_cluster_name "rabbit@rmq-dtc245200120"`. Khi chạy bằng Docker trên máy có hỗ trợ WSL2/ảo hóa, lệnh tương đương là:
>
> ```powershell
> docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200120 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
> ```

---

## 2. Cấu trúc thư mục

```text
Bai7/
├── .gitignore
├── README.md
├── PubSubDemo/                                  # Phần 2 – PI 7.2 (3 project)
│   ├── PubSubDemo.slnx
│   └── src/
│       ├── EventContracts/                      # StudentInfo.cs, EventContracts.cs
│       ├── EventPublisher/                      # Phát sự kiện (all, dup, v2, custom key)
│       └── EventSubscriber/                     # Tạo hàng đợi riêng, bind theo mẫu, ack, chống trùng
├── EventDrivenNotificationSystem/               # Phần 3 – PI 7.3 + BT1 (6 project)
│   ├── EventDrivenNotificationSystem.slnx
│   ├── requests.http                            # Đủ 8 ca REST + ca 9 negotiate SignalR
│   └── src/
│       ├── EduSubmit.Contracts/                 # StudentInfo.cs, Messages.cs
│       ├── Submission.Api/                      # Cổng 5200: nhận bài -> 202, đẩy job + submission.received
│       ├── Grading.Worker/                      # Nhận job, chấm 2s, phát submission.graded trước khi ACK
│       ├── Notification.Api/                    # Cổng 5300: nhận submission.graded + đẩy SignalR hub
│       ├── Submission.RealtimeClient/           # Nộp bài qua REST, theo dõi kết quả qua SignalR
│       └── Analytics.Worker/                    # BT1 (cộng điểm): đếm submission.received & submission.graded
└── anh/
    ├── B1.png … B7.png                          # Ảnh chấm điểm chính
    ├── PT1.png, PT2a.png, PT2b.png, PT3.png, PT4a.png, PT4b.png
    └── tung-buoc/                               # Ảnh kiểm chứng từng bước P1–P5, P7, E1–E7
```

---

## 3. Giải thích kiến trúc và các thành phần

### 3.1. Phần 2 – `PubSubDemo` (Topic Exchange & Pub/Sub)
- **`EventContracts`**: Chứa định danh `StudentInfo` (`dtc245200120`, 4 số cuối `0120`), tên bảng tin `EventNames.Exchange = "demo.events"`, 5 routing key (`order.created`, `order.paid`, `order.shipped`, `user.registered`, `user.updated`) và record `DemoEvent`.
- **`EventPublisher`**: Chỉ biết tên topic exchange `demo.events` và routing key; không khai báo hàng đợi nào và không biết ai đang nghe. Hỗ trợ nhiều chế độ qua tham số dòng lệnh: `all` (phát đủ 5 sự kiện), `dup` (phát 1 sự kiện 2 lần cùng `EventId` để kiểm thử chống trùng), `v2` (gửi thêm trường `Priority` để kiểm chứng tương thích tiến), và routing key bất kỳ (như `order.created.v2` cho PT1).
- **`EventSubscriber`**: Mỗi tiến trình tự tạo một hàng đợi riêng (`exclusive: true`, `autoDelete: true`) đặt tên theo mẫu (`demo.subscriber.order.star`, `demo.subscriber.user.star`, `demo.subscriber.hash`), bind vào `demo.events` theo pattern dòng lệnh. Nhờ vậy mỗi sự kiện được **nhân bản** sang mọi hàng đợi khớp mẫu (3, 2, 5), thay vì chia nhau như work queue ở Bài 6. Cơ chế `ConcurrentDictionary<string, byte>` lưu `EventId` đã gặp để bỏ qua tin trùng lặp mà vẫn gọi `BasicAckAsync` (idempotency).

### 3.2. Phần 3 – `EventDrivenNotificationSystem` (EduSubmit 7.3 + BT1 `Analytics.Worker`)
```text
Submission.RealtimeClient ──POST /api/submissions──▶ Submission.Api (5200)
          │                                              │  ├──(1) Work Queue: edusubmit.grading.jobs──▶ Grading.Worker
          │                                              │  └──(2) Event: submission.received──┐              │
          │                                              │                                     ▼              ▼ (submission.graded)
          │                                              │                             Topic Exchange: edusubmit.submission.events
          │                                              │                                     │              │
          │                                              │                    ┌────────────────┘              └────────────────┐
          │                                              │                    ▼                                                ▼
          └──────SignalR (/hubs/submissions)◀─── Notification.Api (5300)    Analytics.Worker (BT1)
                                                 (edusubmit.notifications.   (edusubmit.analytics.
                                                  submission-graded)          submission-events)
```
- **`Submission.Api` (5200)**: Tiếp nhận bài nộp, cấp mã bắt đầu từ `12001`, đẩy `GradingJobMessage` vào hàng đợi công việc `edusubmit.grading.jobs`, phát sự kiện `submission.received` lên exchange `edusubmit.submission.events` (phục vụ BT1), rồi trả `HTTP 202 Accepted` ngay lập tức. API hoàn toàn không biết `Notification.Api` hay `Analytics.Worker` tồn tại.
- **`Grading.Worker`**: Nhận từng job chấm bài (độ trễ giả lập 2 giây), tính điểm theo độ dài `AnswerText`, **phát sự kiện `submission.graded` trước rồi mới gọi `BasicAckAsync`** để tránh mất kết quả nếu worker sập giữa chừng.
- **`Notification.Api` (5300)**: Đảm nhận hai vai trò trong một tiến trình: (1) `BackgroundService` tiêu thụ sự kiện `submission.graded` từ hàng đợi **bền vững** (`durable: true`) `edusubmit.notifications.submission-graded` và lưu vào `NotificationStore`; (2) SignalR Hub `/hubs/submissions` đẩy `SubmissionGraded` tới đúng nhóm `submission:{id}` đang theo dõi.
- **`Submission.RealtimeClient`**: Mở kết nối SignalR tới cổng `5300`, đăng ký lắng nghe `SubmissionGraded` trước, nộp bài qua REST cổng `5200`, tham gia nhóm `WatchSubmission(12001)`, và chờ tối đa 15 giây.
- **`Analytics.Worker` (BT1 – cộng điểm)**: Dịch vụ thứ ba độc lập, không sửa `Grading.Worker` và không sửa `Notification.Api`. Tự tạo hàng đợi bền `edusubmit.analytics.submission-events`, bind cả `submission.received` và `submission.graded`, đếm số lượng an toàn luồng bằng `Interlocked.Increment` và in thống kê thời gian thực.

---

## 4. Bảng đối chiếu yêu cầu – kết quả thực tế – ảnh minh chứng

### 4.1. Ảnh chấm điểm chính (`anh/`)

| Yêu cầu / Ảnh | Commit | Kết quả thực tế quan sát được | Đường dẫn ảnh |
| --- | --- | --- | --- |
| **B1** – RabbitMQ mang MSSV | `87583254` | RabbitMQ `4.4.2` / Erlang `29.2` chạy trên `localhost:5672`, UI `http://localhost:15672` hiển thị `Cluster rabbit@rmq-dtc245200120`, `.NET 10.0.403`, chỉ có exchange mặc định. | [anh/B1.png](anh/B1.png) |
| **B2** – PubSubDemo 3 / 2 / 5 | `efe77cc5` | 4 cửa sổ terminal trải đều 2×2: Publisher phát 5 sự kiện; `order.*` nhận **3** (`EVT-0120-0d2783`, `394d1c`, `1e6dfe`), `user.*` nhận **2** (`d16bef`, `d2071f`), `#` nhận đủ **5** bản sao cùng `EventId`. | [anh/B2.png](anh/B2.png) |
| **B3** – Exchange có đủ 3 binding | `efe77cc5` | Trang `Exchange %2F/demo.events` (cluster `rabbit@rmq-dtc245200120`) mục `Bindings` hiển thị đủ 3 dòng: `demo.subscriber.hash` (`#`), `demo.subscriber.order.star` (`order.*`), `demo.subscriber.user.star` (`user.*`). | [anh/B3.png](anh/B3.png) |
| **B4** – 4 chương trình EduSubmit + SignalR | `027511ab` | 4 terminal trải đều 2×2: `Submission.Api` nhận bài `12001`; `Grading.Worker` chấm `score=8` và phát `submission.graded`; `Notification.Api` đẩy SignalR nhóm `submission:12001`; client nhận `SignalR: submission 12001 da cham xong, score=8` sau 2 giây. | [anh/B4.png](anh/B4.png) |
| **B5** – RabbitMQ Connections có MSSV | `027511ab` | Tab `Connections` hiển thị rõ `Grading.Worker-dtc245200120` (`running`), `Notification.Api-dtc245200120` (`running`) và `Cluster rabbit@rmq-dtc245200120`. | [anh/B5.png](anh/B5.png) |
| **B6** – `requests.http` trả 200 Graded | `d3010de4` | Hiển thị `requests.http` bên trái (`@id = 12001`, `"studentId": "dtc245200120"`) và kết quả chạy thực tế đủ 8+1 ca bên phải; ca 5 trả `HTTP 200 OK`, `"submissionId":12001,"studentId":"dtc245200120","score":8,"status":"Graded"`. | [anh/B6.png](anh/B6.png) |
| **B7** – `Analytics.Worker` (cộng điểm) | `9eb04e76` | 4 terminal trải đều 2×2: `Analytics.Worker` nhận `submission.received` (`da nhan 1 bai, da cham 0 bai`) rồi `submission.graded` (`da nhan 1 bai, da cham 1 bai`, `Score:10`) cho bài `12001`, không sửa `Grading.Worker` và `Notification.Api`. | [anh/B7.png](anh/B7.png) |
| **PT1** – Phá thử wildcard `*` và `#` | `d449e5a3` | Phát `order.created.v2` (`EVT-0120-1d6303`): `order.*` nhận 0 tin, `order.#` nhận 1 tin. | [anh/PT1.png](anh/PT1.png) |
| **PT2a** – Dừng `Notification.Api` | `d449e5a3` | Nộp 2 bài `12001`, `12002`; `Grading.Worker` vẫn chấm bình thường không lỗi; hàng đợi bền `edusubmit.notifications.submission-graded` tích lũy `Ready = 2`, `Unacked = 0`. | [anh/PT2a.png](anh/PT2a.png) |
| **PT2b** – Chạy lại `Notification.Api` | `d449e5a3` | Khi bật lại, `Notification.Api` tiêu thụ hết cả 2 sự kiện tồn (`12001`, `12002`, `score=8`), hàng đợi về `ready=0, consumers=1`. | [anh/PT2b.png](anh/PT2b.png) |
| **PT3** – Sai routing key `"submission.grade"` | `d449e5a3` | `Grading.Worker` phát không báo lỗi; `Submission.RealtimeClient` chờ hết 15 giây và in `Qua thoi gian cho thong bao SubmissionGraded.`. Đã khôi phục mã nguồn ngay sau khi chụp. | [anh/PT3.png](anh/PT3.png) |
| **PT4a** – Có cơ chế chống trùng | `d449e5a3` | Phát `-- dup` (`EVT-0120-c05405`): lần 1 `Nhan`, lần 2 `Bo qua trung lap: EVT-0120-c05405`. | [anh/PT4a.png](anh/PT4a.png) |
| **PT4b** – Tạm bỏ cơ chế chống trùng | `d449e5a3` | Comment khối `if (!processedIds.TryAdd(...))`: cùng mã `EVT-0120-879011` bị xử lý 2 lần (`lan 1` và `lan 2 - TRUNG`). Đã khôi phục mã nguồn ngay sau khi chụp. | [anh/PT4b.png](anh/PT4b.png) |

### 4.2. Ảnh kiểm chứng từng bước (`anh/tung-buoc/`)

| Bước | Commit | Nội dung kiểm chứng | Đường dẫn ảnh |
| --- | --- | --- | --- |
| P1 | `33486689` | Tạo `PubSubDemo.slnx` (3 project), `dotnet build` 0 lỗi. | [anh/tung-buoc/P1.png](anh/tung-buoc/P1.png) |
| P2 | `0db8d278` | `EventContracts`, `StudentInfo.cs` (`dtc245200120`), sinh 2 `EVT-0120-*` khác nhau. | [anh/tung-buoc/P2.png](anh/tung-buoc/P2.png) |
| P3 | `9e063d09` | Khai báo topic exchange `demo.events` (durable) trên RabbitMQ. | [anh/tung-buoc/P3.png](anh/tung-buoc/P3.png) |
| P4 | `c6bc79ef` | Phát 5 sự kiện `EVT-0120-*` khi chưa có hàng đợi (0 queue -> sự kiện mất). | [anh/tung-buoc/P4.png](anh/tung-buoc/P4.png) |
| P5 | `dcb711d7` | 2 subscriber tạo queue + bind (chưa consume): `hash` Ready 5, `order.star` Ready 3. | [anh/tung-buoc/P5.png](anh/tung-buoc/P5.png) |
| P7 | `4209995d` | Kiểm thử `P7-1` (`-- dup`), `P7-2` (`-- v2` có `Priority`), `P7-3` (`405 RESOURCE_LOCKED`). | [anh/tung-buoc/P7.png](anh/tung-buoc/P7.png) |
| E1 | `6864b3c4` | Tạo `EventDrivenNotificationSystem.slnx` (5 project), `dotnet build` 0 lỗi. | [anh/tung-buoc/E1.png](anh/tung-buoc/E1.png) |
| E2 | `3b5d9987` | `StudentInfo.cs` (`SubmissionIdBase = 12000`) và `Messages.cs`. | [anh/tung-buoc/E2.png](anh/tung-buoc/E2.png) |
| E3 | `e342a815` | `Submission.Api` cổng 5200 trả `202` (`12001`), `404`, `400`, queue `Ready = 1`. | [anh/tung-buoc/E3.png](anh/tung-buoc/E3.png) |
| E4 | `c1f6568d` | `Grading.Worker` nhận và chấm bài tồn `12001` (`score=8`), queue về `Ready = 0`. | [anh/tung-buoc/E4.png](anh/tung-buoc/E4.png) |
| E5 | `44cd916a` | `Grading.Worker` khai báo `edusubmit.submission.events` (topic) và phát `submission.graded`. | [anh/tung-buoc/E5.png](anh/tung-buoc/E5.png) |
| E6 | `69ba6ccf` | `Notification.Api` nhận sự kiện, `404` khi hỏi sớm -> `200 Graded` sau 4s, API vẫn `Processing`. | [anh/tung-buoc/E6.png](anh/tung-buoc/E6.png) |
| E7 | `2a9c09f8` | SignalR hub `/hubs/submissions/negotiate` trả `200` (3 transport), GET trả `400`. | [anh/tung-buoc/E7.png](anh/tung-buoc/E7.png) |

---

## 5. Kết quả phá thử PT1–PT4

| Mã | Thao tác | Dự đoán trước khi chạy | Kết quả thực tế quan sát được | Giải thích | Ảnh |
| --- | --- | --- | --- | --- | --- |
| **PT1** | Chạy subscriber `order.*` và `order.#`, phát `order.created.v2` | `order.*` không khớp vì có 3 từ; `order.#` khớp vì `#` đại diện không hoặc nhiều từ. | `order.*` không in dòng `Nhan` nào; `order.#` nhận `[dtc245200120] [10:03:49] Nhan: EVT-0120-1d6303 [order.created.v2] v1.0 - Su kien order.created.v2 #1`. | Trong Topic Exchange, dấu `*` chỉ khớp **đúng một** phân đoạn giữa hai dấu chấm (nên `order.*` chỉ khớp 2 cấp như `order.created`), còn `#` khớp **0, 1 hoặc nhiều** phân đoạn (nên `order.#` khớp cả 3 cấp `order.created.v2`). | [PT1.png](anh/PT1.png) |
| **PT2** | Bật đủ 3 dịch vụ, dừng `Notification.Api`, gửi ca 3 hai lần, xem Queues, rồi bật lại `Notification.Api` | Worker không lỗi vì chỉ phát lên exchange; hai sự kiện nằm chờ trong hàng đợi bền `edusubmit.notifications.submission-graded` và được xử lý hết khi bật lại. | **PT2a:** API trả `202` cho `12001` và `12002`; `Grading.Worker` chấm xong cả hai (`score=8`) không có lỗi; UI hiển thị `edusubmit.notifications.submission-graded`: **`Ready = 2, Unacked = 0, Total = 2`**. **PT2b:** Ngay khi bật lại `Notification.Api`, log nhận đủ cả `12001` và `12002` (`score=8`), queue về **`ready=0, consumers=1`**. | Khác với P4-3 (phát khi chưa từng có queue/binding nên tin bị mất hẳn), ở EduSubmit hàng đợi của `Notification.Api` đã được khai báo **bền vững** (`durable: true`, `autoDelete: false`) và đã bind trước đó nên RabbitMQ giữ nguyên 2 sự kiện trên broker cho đến khi dịch vụ sống lại. | [PT2a.png](anh/PT2a.png)<br>[PT2b.png](anh/PT2b.png) |
| **PT3** | Tạm sửa `Grading.Worker` phát với `routingKey: "submission.grade"` (thiếu chữ `d`), chạy lại và chạy client | Worker không báo lỗi vì `mandatory: false`; exchange không tìm thấy binding nào khớp nên âm thầm bỏ sự kiện; client chờ đủ 15 giây rồi timeout. | `Grading.Worker` in `Da cham submission 12001: score=8. Da phat event submission.graded.` mà không có exception; `Submission.RealtimeClient` chờ 15 giây (`10:10:24` -> `10:10:39`) rồi in `Qua thoi gian cho thong bao SubmissionGraded.`. Đã khôi phục mã gốc sau khi chụp. | Sự cố sai routing key trong pub/sub là lỗi im lặng (silent drop): broker không trả lỗi khi không có queue nào khớp mẫu nếu `mandatory: false`. Trong hệ thống thật nên dùng hằng số chung (như `MessagingNames.SubmissionGradedRoutingKey`) và giám sát metrics/alternate exchange. | [PT3.png](anh/PT3.png) |
| **PT4** | Chạy `order.*` + phát `-- dup` khi có chống trùng (**PT4a**) và khi tạm comment khối `if (!processedIds.TryAdd(...))` (**PT4b**) | Khi có chống trùng: chỉ xử lý lần 1, lần 2 bỏ qua. Khi bỏ chống trùng: xử lý cả 2 lần cùng `EventId`. | **PT4a:** `EVT-0120-c05405` lần 1 `Nhan`, lần 2 `Bo qua trung lap: EVT-0120-c05405`. **PT4b:** `EVT-0120-879011` bị in `Nhan` cả 2 lần (`lan 1` và `lan 2 - TRUNG`). Đã khôi phục mã gốc sau khi chụp. | RabbitMQ giao tin theo mô hình *at-least-once* nên một sự kiện có thể đến nhiều lần. Nếu thiếu kiểm tra idempotency trên sự kiện quan trọng như “đã thanh toán”, hệ thống thật có thể trừ tiền/cộng điểm/giao hàng hai lần. Cần lưu `EventId` đã xử lý vào CSDL/Redis (không chỉ RAM) để bền vững qua các lần khởi động lại. | [PT4a.png](anh/PT4a.png)<br>[PT4b.png](anh/PT4b.png) |

---

## 6. Kết quả chạy `requests.http` (8 ca REST + ca 9 SignalR negotiate)

Tệp kiểm thử: [EventDrivenNotificationSystem/requests.http](EventDrivenNotificationSystem/requests.http)

| Ca | Request | Mong đợi | Kết quả thực tế |
| --- | --- | --- | --- |
| 1 | `GET http://localhost:5200/` | `200` | `HTTP 200 OK` – `Submission.Api (Bai 7) [dtc245200120] dang chay.` |
| 2 | `GET http://localhost:5300/` | `200` | `HTTP 200 OK` – `{"service":"Notification.Api","student":"dtc245200120","status":"running"}` |
| 3 | `POST http://localhost:5200/api/submissions` | `202` | `HTTP 202 Accepted` – `{"submissionId":12001,"status":"Processing","statusUrl":"/api/submissions/12001"}` |
| 4 | `GET http://localhost:5200/api/submissions/12001` | `200 Processing` | `HTTP 200 OK` – `{"submissionId":12001,"status":"Processing"}` |
| 5 | `GET http://localhost:5300/api/submissions/12001/notifications` | `200 Graded` | `HTTP 200 OK` – `{"submissionId":12001,"studentId":"dtc245200120","score":8,"status":"Graded","gradedAt":"..."}` |
| 6 | `GET http://localhost:5300/api/submissions/99999/notifications` | `404` | `HTTP 404` |
| 7 | `GET http://localhost:5200/api/submissions/99999` | `404` | `HTTP 404` |
| 8 | `POST http://localhost:5200/api/submissions` (JSON hỏng) | `400` | `HTTP 400` |
| 9 | `POST http://localhost:5300/hubs/submissions/negotiate?negotiateVersion=1` | `200` | `HTTP 200 OK` – có `connectionId`, `connectionToken`, và 3 transport (`WebSockets`, `ServerSentEvents`, `LongPolling`) |

---

## 7. Trả lời các câu hỏi chính trong tài liệu

1. **Vì sao `P4-3` mất sự kiện còn `PT2` không mất?**  
   Ở `P4-3`, exchange `demo.events` chưa có bất kỳ hàng đợi nào bind vào; exchange bản chất chỉ định tuyến chứ không lưu trữ nên sự kiện phát ra bị bỏ ngay lập tức. Ở `PT2`, hàng đợi `edusubmit.notifications.submission-graded` đã được khai báo **bền vững** (`durable: true`, `autoDelete: false`) và bind sẵn từ trước, nên khi `Notification.Api` tắt tạm thời, sự kiện vẫn nằm chờ an toàn trong hàng đợi.
2. **Vì sao `Grading.Worker` phải phát `submission.graded` TRƯỚC rồi mới `BasicAckAsync`?**  
   Nếu worker ACK trước rồi sập trước khi kịp phát sự kiện, job đã bị xóa khỏi hàng đợi và kết quả chấm bị mất vĩnh viễn. Ngược lại, phát trước rồi ACK sau có thể gây phát trùng nếu worker sập đúng giữa hai bước, nhưng bên nhận có thể khử trùng bằng `EventId` / `SubmissionId` (idempotency). “Trùng thì chữa được, mất thì không.”
3. **Vì sao `Submission.Api` vẫn trả `"Processing"` sau khi bài đã chấm xong (ca 4 / E6-5) và cách khắc phục?**  
   Kết quả chấm đi theo sự kiện `submission.graded` tới `Notification.Api`, không quay ngược về `Submission.Api`. Để API cập nhật trạng thái sang `"Graded"` mà **không** để `Grading.Worker` gọi trực tiếp API, chỉ cần cho `Submission.Api` thêm một `BackgroundService` với hàng đợi riêng bind vào `submission.graded` (một subscriber nữa trên cùng topic exchange).
4. **Hậu quả nếu thiếu `EventId` chống trùng ở PT4 trong hệ thống thật là gì?**  
   Do RabbitMQ hoạt động theo mô hình *at-least-once*, một tin `order.paid` giao lặp có thể khiến hệ thống trừ tiền, xuất hóa đơn, cộng điểm thưởng hoặc gửi email xác nhận hai lần.
5. **Giải thích lỗi P3-4 (`406 PRECONDITION_FAILED`) và P7-3 (`405 RESOURCE_LOCKED`):**  
   - `P3-4`: Tên exchange + loại (`topic`) + `durable` là hợp đồng; khai báo lại `demo.events` là `fanout` bị RabbitMQ từ chối ngay (`406 PRECONDITION_FAILED`).  
   - `P7-3`: Hàng đợi `exclusive: true` chỉ thuộc về một connection duy nhất; mở thêm subscriber thứ hai cùng pattern `order.*` sẽ bị chặn (`405 RESOURCE_LOCKED`).

---

## 8. Tự đánh giá và các giới hạn còn lại

- `NotificationStore`, `SubmissionStore`, và `processedIds` lưu trong bộ nhớ RAM để tập trung minh họa luồng Pub/Sub; khi khởi động lại tiến trình dữ liệu sẽ mất. Hệ thống triển khai thực tế cần thay bằng CSDL / Redis.
- Trong `Submission.Api`, `RabbitMqPublisher` mở connection mới mỗi lần gửi cho ngắn gọn, dễ đọc; môi trường production nên dùng connection singleton kết hợp channel pool / automatic recovery.
- **Chưa có phần mở rộng không bắt buộc:** BT3 (`notifications.jsonl` + DLQ) không triển khai; bài đã hoàn thành đầy đủ phần bắt buộc (`PubSubDemo` P1–P7, `EduSubmit` E1–E9, `PT1`–`PT4`, 8 ca `requests.http` + ca 9 negotiate) và phần cộng điểm **BT1 (`Analytics.Worker`, ảnh `B7.png`)**.
