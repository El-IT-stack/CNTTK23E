# Bài 7 — Event-driven và pub/sub với RabbitMQ

- **Sinh viên:** Trịnh Ngọc Tường
- **MSSV:** `dtc245200211`
- **Học phần:** Phát triển ứng dụng phân tán — PI 7.2, PI 7.3
- **Tài liệu đối chiếu:** `Bai7_Hướng_dẫn_SV.pdf`, 46 trang, TS. Dương Thu Mây.
- **Phạm vi:** PubSubDemo, EduSubmit 7.3, PT1–PT4, BT1 Analytics.Worker và BT3 nhật ký thông báo.

## 1. Cấu trúc và môi trường

```text
Bai7/
├── PubSubDemo/
│   ├── PubSubDemo.slnx
│   └── src/{EventContracts,EventPublisher,EventSubscriber}/
├── EventDrivenNotificationSystem/
│   ├── EventDrivenNotificationSystem.slnx
│   ├── requests.http
│   └── src/
│       ├── EduSubmit.Contracts/
│       ├── Submission.Api/
│       ├── Grading.Worker/
│       ├── Notification.Api/
│       ├── Submission.RealtimeClient/
│       └── Analytics.Worker/
├── anh/                 B1–B7 và ảnh PT1–PT4
├── evidence/            Log kiểm tra lại và báo cáo verification.txt
├── scripts/verify.py    Kiểm tra tích hợp bằng Python chuẩn
└── README.md
```

| Thành phần | Cấu hình |
|---|---|
| .NET SDK kiểm tra lại | `10.0.405`; các project dùng `net10.0` |
| RabbitMQ | Docker image `rabbitmq:3-management`; ảnh minh chứng hiển thị RabbitMQ 3.13.7 |
| RabbitMQ.Client | `7.2.2` |
| Microsoft.AspNetCore.SignalR.Client | `10.0.15` |
| Cổng AMQP / quản trị | `5672` / `15672` |
| Submission.Api / Notification.Api | `5200` / `5300` |
| REST Client | Extension VS Code dùng với `requests.http` |

MSSV được khai báo trong `StudentInfo.cs` của hai thư viện hợp đồng. EventId có dạng `EVT-0211-xxxxxx`; mã bài nộp bắt đầu từ `int.Parse("0211") × 100 + 1 = 21101`. Tên kết nối RabbitMQ có MSSV.

## 2. Khởi động RabbitMQ

Mở Docker Desktop, kiểm tra `docker ps -a`. Nếu cổng 5672/15672 đang được container khác sử dụng, dừng đúng container đó khi không còn dùng. Không xóa container hoặc dữ liệu của dự án khác.

Chạy trong terminal riêng:

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200211 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Chờ `Server startup complete`, mở <http://localhost:15672>, đăng nhập `guest / guest`. Node cần hiển thị `rabbit@rmq-dtc245200211`. Giữ terminal Docker mở.

`--rm` xóa container khi dừng; khi không gắn volume, dữ liệu broker mất theo. Durable queue bảo vệ hàng đợi khi **dịch vụ nhận tắt**, không giữ được dữ liệu khi container bị xóa.

**B1 — RabbitMQ mang MSSV:**

![B1 — RabbitMQ](anh/B1.png)

## 3. PubSubDemo — PI 7.2

Publisher phát sự kiện lên topic exchange `demo.events`. Mỗi Subscriber tạo hàng đợi riêng và bind theo mẫu; các hàng đợi phù hợp đều nhận bản sao.

| Mẫu | Hàng đợi | Khi phát 5 sự kiện mặc định |
|---|---|---:|
| `order.*` | `demo.subscriber.order.star` | 3 |
| `user.*` | `demo.subscriber.user.star` | 2 |
| `#` | `demo.subscriber.hash` | 5 |

Các hàng đợi demo dùng `durable: false`, `exclusive: true`, `autoDelete: true`. Đóng kết nối sở hữu thì hàng đợi bị xóa. Hai Subscriber cùng mẫu dùng cùng tên hàng đợi sẽ gặp `RESOURCE_LOCKED`.

### Chạy chương trình

Trong thư mục `Bai7/PubSubDemo`, build khi các chương trình của solution đã dừng:

```powershell
dotnet build
```

Mở bốn terminal tại thư mục đó, chạy ba Subscriber trước và chờ sẵn sàng rồi chạy Publisher:

```powershell
# Terminal 1
dotnet run --project src/EventSubscriber -- "order.*"
# Terminal 2
dotnet run --project src/EventSubscriber -- "user.*"
# Terminal 3
dotnet run --project src/EventSubscriber -- "#"
# Terminal 4
dotnet run --project src/EventPublisher
```

Các chế độ bổ sung:

```powershell
dotnet run --project src/EventPublisher -- dup
dotnet run --project src/EventPublisher -- v2
dotnet run --project src/EventPublisher -- order.created 3
dotnet run --project src/EventPublisher -- order.created.v2
```

`dup` gửi hai tin cùng EventId; Subscriber xử lý một lần rồi in `Bo qua trung lap`, vẫn ack bản trùng. Danh sách EventId ở RAM và mất khi Subscriber dừng. `v2` thêm trường `Priority`; Subscriber cũ bỏ qua trường không biết và vẫn đọc được. `order.created.v2` là routing key ba từ, khác với chế độ phiên bản dữ liệu `v2`.

### Kết quả kiểm tra

| Mốc | Kỳ vọng và kết quả |
|---|---|
| P1–P2 | Build thành công; MSSV đúng, 5 routing key, EventId tiền tố `EVT-0211-` |
| P3 | Exchange topic durable; thử đổi fanout nhận 406; tắt broker thì không kết nối được — đã thực hiện trong quá trình làm bài |
| P4 | Phát 5 tin khi chưa có binding: sự kiện không được lưu chờ |
| P5 | Chỉ tạo queue/binding, chưa consume: Ready 3/5, Consumers 0; đóng Subscriber thì queue biến mất |
| P6 | Nhận 3/2/5; cùng sự kiện có cùng EventId ở các Subscriber; ba binding |
| P7 | Chống trùng hoạt động; v2 đọc được; Subscriber thứ hai cùng queue bị `RESOURCE_LOCKED` |

P1/P6/P7 được kiểm tra lại tự động trên code cuối cùng. P3–P5 là các thử nghiệm ở phiên bản từng bước đã thực hiện trước đó, không được giả định là đã chạy lại bằng script kiểm tra cuối.

![B2 — Publisher và ba Subscriber](anh/B2.png)

![B3 — Ba binding của demo.events](anh/B3.png)

## 4. EduSubmit 7.3 — PI 7.3

```mermaid
flowchart LR
    Client[Submission.RealtimeClient] -->|POST bài, nhận 202| API[Submission.Api]
    API -->|GradingJobMessage| Jobs[edusubmit.grading.jobs]
    Jobs --> Worker[Grading.Worker]
    Worker -->|submission.graded| Exchange[edusubmit.submission.events]
    API -->|submission.received — BT1| Exchange
    Exchange -->|submission.graded| NQ[Hàng đợi notifications]
    NQ --> Notification[Notification.Api]
    Notification -->|SignalR: SubmissionGraded| Client
    Exchange -->|received và graded| AQ[Hàng đợi analytics]
    AQ --> Analytics[Analytics.Worker]
```

Worker chỉ phát sự kiện, không gọi HTTP/gRPC tới Notification.Api. Notification.Api dùng `BackgroundService` nhận RabbitMQ và `IHubContext` gửi tới nhóm `submission:<id>`. Máy khách gọi `WatchSubmission(id)` để tham gia nhóm.

| Tên | Vai trò |
|---|---|
| `edusubmit.grading.jobs` | Hàng đợi công việc durable, mỗi job được một consumer xử lý tại một thời điểm |
| `edusubmit.submission.events` | Topic exchange durable |
| `edusubmit.notifications.submission-graded` | Queue durable, không exclusive, không auto-delete; bind `submission.graded` |
| `edusubmit.analytics.submission-events` | Queue riêng của Analytics, bind `submission.received` và `submission.graded` |

Worker chấm theo độ dài câu trả lời sau `Trim()`: từ 80 ký tự được 10; từ 40 được 8; từ 12 được 6; còn lại được 3. Worker giả lập xử lý 2 giây, phát sự kiện trước khi ack job.

### Cách chạy

Trong `Bai7/EventDrivenNotificationSystem`, dừng các chương trình trước khi build:

```powershell
dotnet build
```

Mỗi lệnh dưới đây chạy trong một terminal riêng. Chạy Analytics và Notification trước khi nộp bài để các binding đã sẵn sàng:

```powershell
dotnet run --project src/Analytics.Worker
dotnet run --project src/Notification.Api
dotnet run --project src/Grading.Worker
dotnet run --project src/Submission.Api
```

Chờ cả bốn dịch vụ sẵn sàng, sau đó chạy máy khách trong terminal thứ năm:

```powershell
dotnet run --project src/Submission.RealtimeClient
```

Kết quả: API trả `Processing`, khoảng 2 giây sau máy khách in `SignalR: submission ... da cham xong, score=8`. Máy khách đợi tối đa 15 giây.

![B4 — Luồng nhận kết quả qua SignalR](anh/B4.png)

![B5 — Kết nối RabbitMQ của Worker và Notification](anh/B5.png)

### requests.http và kết quả thực tế

Mở [requests.http](EventDrivenNotificationSystem/requests.http) bằng VS Code REST Client. Chạy lần lượt ca 1–8. Ca 3 có tên `submit`; biến `@id` tự lấy `submissionId` từ phản hồi ca 3 gần nhất. **Phải chạy ca 3 trước ca 4 và 5.** Đợi khoảng 3 giây trước ca 5. JSON ca 8 cố ý hỏng.

| Ca | Nội dung | Mong đợi | Kiểm tra lại |
|---:|---|---|---|
| 1 | GET Submission.Api `/` | 200, MSSV | Đạt |
| 2 | GET Notification.Api `/` | 200, MSSV | Đạt |
| 3 | POST `/api/submissions` | 202, Processing, mã bài | Đạt, bài đầu `21101` |
| 4 | GET trạng thái tại API | 200, Processing | Đạt |
| 5 | GET thông báo sau chấm | 200, Graded, score 8 | Đạt |
| 6 | GET thông báo bài 99999 | 404 | Đạt |
| 7 | GET trạng thái bài 99999 | 404 | Đạt |
| 8 | POST JSON hỏng | 400 | Đạt |
| 9 | POST SignalR negotiate | 200, connectionId | Đạt |

![B6 — Phản hồi Graded trong REST Client](anh/B6.png)

Submission.Api vẫn lưu `Processing` sau khi Worker chấm: kết quả đi tới Notification.Api và chưa cập nhật ngược về kho trạng thái API. Để cập nhật mà Worker không gọi API, API có thể đăng ký `submission.graded` qua một queue riêng rồi cập nhật kho của mình.

## 5. Phá thử PT1–PT4

Phần kỳ vọng bên dưới được tổng hợp khi hoàn thiện README. Không có bản ghi dự đoán ban đầu được lưu trong thư mục trước lúc rà soát, nên không coi đây là bằng chứng đã ghi dự đoán trước khi chạy. Kết quả thực tế đối chiếu ảnh đã chụp và các lần thử trong quá trình làm bài.

### PT1 — Wildcard

- **Thao tác:** bật `order.*`, `order.#`, phát `order.created.v2`.
- **Kỳ vọng theo quy tắc:** `order.*` không nhận; `order.#` nhận.
- **Thực tế:** Subscriber `order.#` nhận tin, `order.*` không nhận; kiểm tra lại cũng đạt.
- **Giải thích:** routing key có ba từ. `*` thay đúng một từ, `#` thay không hoặc nhiều từ. Sau `order` có hai từ `created.v2`, nên không khớp `order.*`.

![PT1 — So sánh wildcard](anh/PT1.png)

### PT2 — Dịch vụ thông báo tạm dừng

- **Thao tác:** tắt riêng Notification.Api, nộp hai bài, chờ Worker chấm; sau đó bật lại Notification.Api.
- **Kỳ vọng:** Worker tiếp tục làm việc; queue notifications giữ hai sự kiện; bật lại thì nhận được cả hai.
- **Thực tế:** khi tắt, Ready 2 và Consumers 0; Worker vẫn chấm và phát sự kiện. Bật lại, Notification.Api nhận hai sự kiện và Ready về 0. Kiểm tra lại tự động đạt cả hai trạng thái.
- **Giải thích:** queue và binding đã tồn tại, queue không auto-delete khi dịch vụ tắt. Sự kiện được định tuyến vào queue để chờ consumer. Khác P4: lúc chưa có queue/binding, exchange không lưu tin để giao sau.

![PT2a — Hai sự kiện chờ](anh/PT2a.png)

![PT2b — Nhận lại khi dịch vụ bật](anh/PT2b.png)

### PT3 — Routing key sai

- **Thao tác:** tạm sửa routing key trong hàm publish của Worker thành `submission.grade`, còn binding giữ `submission.graded`; chạy máy khách.
- **Kỳ vọng:** Worker vẫn chấm, Notification không nhận sự kiện cho bài đó, máy khách hết thời gian chờ.
- **Thực tế:** máy khách in `Qua thoi gian cho thong bao SubmissionGraded.` sau 15 giây; ảnh PT3 lưu code sai và log. Đây là thử nghiệm đã thực hiện trước khi rà soát, không sửa code cuối để chạy lại.
- **Giải thích:** routing key không khớp binding. `mandatory: false` không yêu cầu trả lại tin không định tuyến được. Log Worker ghi cứng chữ `submission.graded`, nên dòng log không chứng minh routing key thực tế đúng.
- **Khôi phục:** code cuối dùng lại `MessagingNames.SubmissionGradedRoutingKey`; luồng SignalR đã được kiểm tra lại thành công.

![PT3 — Sai routing key và hết thời gian chờ](anh/PT3.png)

### PT4 — Xử lý trùng

- **Thao tác:** phát `-- dup` khi có chống trùng; sau đó comment cả khối `if (!processedIds.TryAdd(...))`, chạy lại Subscriber và phát `-- dup`.
- **Kỳ vọng:** có chống trùng thì xử lý một lần; bỏ chống trùng thì xử lý hai lần.
- **Thực tế:** PT4a có một dòng `Nhan` và một dòng `Bo qua trung lap` cùng EventId; PT4b có hai dòng `Nhan` cùng EventId.
- **Giải thích:** RabbitMQ có thể giao lại tin chưa được ack; ứng dụng cần idempotency. Xử lý thanh toán hai lần có thể trừ tiền hoặc ghi nhận giao dịch hai lần.
- **Khôi phục:** khối chống trùng đã được bật lại; script kiểm tra cuối xác nhận xử lý một lần và ack bản trùng. PT4b không được tái chạy bằng cách vô hiệu hóa code cuối.

![PT4a — Có chống trùng](anh/PT4a.png)

![PT4b — Tạm bỏ chống trùng](anh/PT4b.png)

## 6. BT1 — Analytics.Worker

Submission.Api phát thêm `submission.received` sau khi đẩy job. Analytics.Worker có queue riêng và hai binding, đếm theo routing key rồi in JSON và số đếm. Việc thêm Analytics không yêu cầu Worker hoặc Notification gọi tới Analytics.

Ảnh B7 có cả `submission.received` và `submission.graded` của cùng mã bài. Nếu còn job cũ được chấm sau khi Analytics mới đăng ký, số đã chấm có thể lớn hơn số đã nhận: sự kiện nhận bài cũ đã phát trước khi queue Analytics tồn tại. Bộ đếm hiện là bộ đếm sự kiện trong RAM, chưa loại trùng và mất khi khởi động lại.

![B7 — Analytics nhận đủ hai sự kiện](anh/B7.png)

## 7. BT3 — Nhật ký notifications.jsonl

Notification.Api gọi `File.AppendAllTextAsync` để ghi mỗi sự kiện thành một dòng JSON trước khi lưu kết quả, gửi SignalR và ack. Tệp nằm tại:

```text
EventDrivenNotificationSystem/src/Notification.Api/bin/Debug/net10.0/notifications.jsonl
```

Đọc tệp từ thư mục `EventDrivenNotificationSystem`:

```powershell
Get-Content -LiteralPath "src/Notification.Api/bin/Debug/net10.0/notifications.jsonl" -Tail 5
```

Nếu gặp `IOException` hoặc `UnauthorizedAccessException`, dịch vụ ghi log lỗi, gọi `BasicNackAsync(..., requeue: false)` và không đi tiếp tới ack. Không dùng `requeue: true` vô hạn vì lỗi tệp chưa sửa sẽ khiến tin liên tục được giao lại rồi thất bại. Không cấu hình dead-letter exchange thì tin bị từ chối sẽ bị loại bỏ; hệ thống thực tế nên có retry giới hạn và nơi lưu tin lỗi.

Kiểm tra lại đã xác nhận luồng ghi thành công và JSON chứa mã bài cùng điểm 8. Nhánh lỗi ghi tệp đã được đối chiếu code, **chưa được thử bằng cách gây lỗi I/O**. Tệp runtime nằm trong `bin`, được Git bỏ qua; mẫu kết quả được lưu tại [notifications-sample.jsonl](evidence/notifications-sample.jsonl).

## 8. Kiểm tra lại và giới hạn của bản học tập

Ngày 23/12/2026, hai solution build thành công với **0 warning, 0 error**. Các ca chạy lại và log được lưu tại [verification.txt](evidence/verification.txt). Kiểm tra HTTP tự động gửi các request tương đương ca 1–9; ảnh B6 là minh chứng chạy REST Client trước đó.

Có thể chạy lại bằng Python 3 chuẩn, sau khi RabbitMQ sẵn sàng và đã dừng tất cả ứng dụng Bài 7 để tránh trùng cổng/consumer:

```powershell
# Chạy tại thư mục gốc repository; dùng python hoặc py tùy máy.
python Bai7/scripts/verify.py
```

Script build hai solution, chạy PubSub, kiểm tra HTTP/SignalR/Analytics/JSONL và PT2; gửi bài mẫu vào các queue của bài, ghi log vào `evidence`, rồi dừng các tiến trình do nó tạo. Không chạy script đồng thời với phiên làm bài thủ công. Không có yêu cầu chụp thêm ảnh cho lượt rà soát này.

Các giới hạn cần hiểu:

- Kho trạng thái, kết quả và bộ chống trùng ở RAM; API khởi động lại sẽ dùng lại dãy mã từ 21101. Dữ liệu cũ trong Notification có thể gây nhầm khi thử lại, nên luôn theo mã phản hồi mới và đối chiếu log.
- Queue durable và tin persistent chưa tự tạo bảo đảm đầu cuối. Bản này chưa bật publisher confirms, chưa có transactional outbox; gửi job và phát sự kiện là hai thao tác riêng.
- Máy khách tham gia nhóm sau khi POST; thời gian chấm giả lập 2 giây giúp demo, nhưng chưa loại bỏ hoàn toàn trường hợp kết quả tới trước lúc tham gia nhóm. Reconnect cũng chưa tự đăng ký lại nhóm.
- Nhật ký và Analytics chưa có cơ chế loại trùng bền vững. Bộ nhận kiểm tra đối tượng null, chưa xử lý đầy đủ mọi JSON sai cấu trúc từ broker.
- Đây là cấu hình học tập dùng `guest` trên localhost, chưa có xác thực/phân quyền máy khách SignalR cho môi trường triển khai.

## 9. Lịch sử Git

Trước khi rà soát, Bài 7 có commit P1 `141c8041`. Các mốc còn thiếu được **bổ sung ngày 23/12/2026 từ trạng thái code đã hoàn thành**, chia lại theo các phiên bản trung gian trong PDF; không đổi ngày commit và không sửa lịch sử cũ. Đây không phải bằng chứng rằng từng commit đã được tạo ngay lúc làm bước đó ban đầu. Kiểm thử tự động trong mục 8 áp dụng cho phiên bản cuối.

Các nhóm commit: B0 (ảnh môi trường), P2–P7 (hợp đồng, publisher, subscriber, chống trùng), E1–E9 (solution, hợp đồng, API, Worker, Notification, SignalR, client, requests), BT1, BT3 và PT/README/kiểm tra lại. Tổng số commit Bài 7 đáp ứng mốc ≥ 8 của tài liệu.

Kiểm tra lịch sử từ thư mục gốc repository:

```powershell
git log --oneline -- Bai7
git rev-list --count HEAD -- Bai7
git status --short -- Bai7
```

Chỉ thay đổi thuộc `Bai7` được đưa vào các commit bổ sung; các bài và dự án khác giữ nguyên trạng thái Git đang có. Chưa push lên remote.
