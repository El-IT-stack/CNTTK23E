# Bài 7 — Event-driven và pub/sub với RabbitMQ

Sinh viên: **Hoàng Tiến Anh — dtc235200025**. Mã bài nộp đầu: **2501**; mã sự kiện `EVT-0025-xxxxxx`; broker `rabbit@rmq-dtc235200025`.

## Chạy bài

Bài này dùng container riêng `bai7-rabbitmq-dtc235200025`, giữ lại các container cũ. Nếu chưa có container, tạo một lần:

```powershell
docker run -d --name bai7-rabbitmq-dtc235200025 --hostname rmq-dtc235200025 -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Container đã có thì chỉ bật lại:

```powershell
docker start bai7-rabbitmq-dtc235200025
docker exec bai7-rabbitmq-dtc235200025 rabbitmq-diagnostics -q ping
```

Trang quản trị: http://localhost:15672, đăng nhập guest/guest. RabbitMQ cũ cần dừng để cổng 5672/15672 còn trống.

Mở PowerShell tại thư mục Bài 7, build trước khi chạy:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
. .\scripts\env.ps1
& .\scripts\build.ps1
```

PubSubDemo: chạy mỗi lệnh ở một terminal riêng; ở mỗi terminal mới, chạy `env.ps1` như trên để nhận PATH .NET.

```powershell
dotnet run --no-build --project .\PubSubDemo\src\EventSubscriber -- "order.*"
dotnet run --no-build --project .\PubSubDemo\src\EventSubscriber -- "user.*"
dotnet run --no-build --project .\PubSubDemo\src\EventSubscriber -- "#"
dotnet run --no-build --project .\PubSubDemo\src\EventPublisher
```

EduSubmit: chạy lần lượt mỗi lệnh ở một terminal riêng, đợi các dịch vụ sẵn sàng rồi mới chạy client:

```powershell
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Submission.Api
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Notification.Api
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Grading.Worker
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Analytics.Worker
dotnet run --no-build --project .\EventDrivenNotificationSystem\src\Submission.RealtimeClient
```

Kiểm tra REST bằng [requests.http](EventDrivenNotificationSystem/requests.http) hoặc `& .\scripts\test-http.ps1`. Ctrl+C dừng ứng dụng; `docker stop bai7-rabbitmq-dtc235200025` dừng broker và giữ container.

## Phạm vi đã triển khai

| Phần đề | Mã nguồn |
|---|---|
| PI 7.2, PubSubDemo | EventContracts, EventPublisher, EventSubscriber; topic exchange, 5 routing key, hàng đợi riêng exclusive, manual ACK, chống trùng EventId, chế độ dup/v2/key tùy ý |
| PI 7.3, EduSubmit | Submission.Api (5200), Grading.Worker, Notification.Api (5300), Submission.RealtimeClient, contracts |
| Kiểm thử REST | requests.http đủ 8 ca và ca negotiate bổ sung; scripts/test-http.ps1 tự kiểm tra mã HTTP và dữ liệu |
| BT1 | Analytics.Worker có hàng đợi bền riêng, nhận submission.received/submission.graded và đếm ID duy nhất |
| BT3 | Notification.Api dùng File.AppendAllTextAsync ghi notifications.jsonl; lỗi I/O/quyền thì NACK requeue=false |
| PT1–PT4 | Các ca phá thử và giải thích trong bảng bên dưới; mặc định mã nguồn ở trạng thái đúng |

Tài liệu ghi BT1 rồi BT3, không có yêu cầu BT2 riêng. Bản trích nội dung đề: [yeu_cau_bai7.txt](yeu_cau_bai7.txt).

## Luồng xử lý và hợp đồng

```mermaid
flowchart LR
  C[RealtimeClient] -->|POST REST| A[Submission.Api :5200]
  A -->|job| Q[edusubmit.grading.jobs]
  Q --> W[Grading.Worker]
  A -->|submission.received| X[Topic: edusubmit.submission.events]
  W -->|submission.graded| X
  X --> NQ[Notification queue durable]
  NQ --> N[Notification.Api :5300]
  N -->|SignalR: submission:ID| C
  N --> J[notifications.jsonl]
  X --> AQ[Analytics queue durable]
  AQ --> AN[Analytics.Worker]
```

API trả `202 Processing` sau khi gửi job; kết quả chấm đi qua sự kiện và SignalR. Theo đúng bài gốc, GET ở Submission.Api **vẫn Processing** sau khi chấm; GET ở Notification.Api trả `Graded` và điểm. Chấm theo độ dài sau Trim: dưới 12 → 3; từ 12 → 6; từ 40 → 8; từ 80 → 10.

Job và kết quả dùng persistent message; worker phát với publisher confirms trước khi ACK job. Điều này không bảo đảm exactly-once: nếu sập sau publish nhưng trước ACK, job có thể được giao lại. PubSubDemo chống trùng trong RAM. Notification.Api có thể ghi/đẩy lại cùng kết quả nếu sự kiện được giao lại. Analytics đếm ID duy nhất trong RAM, không phải tổng lịch sử bền.

## Kiểm tra và giới hạn

Hai solution đã build trên .NET SDK 10.0.403 với RabbitMQ.Client 7.2.2 và SignalR.Client 10.0.0, mỗi solution **0 warning, 0 error**. Restore dùng các gói có sẵn trên máy vì môi trường không truy cập được NuGet.

Đã chạy Submission.Api thật ở cổng 5200 và kiểm tra: GET `/` → 200 có MSSV; GET bài không tồn tại → 404; POST JSON hỏng → 400; POST thiếu dữ liệu hợp lệ → 400. Hai API dùng console logging để không phụ thuộc quyền ghi Windows Event Log.

Đã chạy đủ **9 ca HTTP đạt** với submission **2502**: HTTP 200/200/202/200/200/404/404/400/200; kết quả ca 5 là Graded, score=8; negotiate có connectionId. RealtimeClient đã nhận push SignalR thật cho submission **2503**, score=8, từ 10:20:52 đến 10:20:54 ngày 23/12/2026 (UTC+7).

Đã truy cập broker thực tế `rabbit@rmq-dtc235200025`, xác nhận 3 binding `order.*`, `user.*`, `#` và chụp trang quản trị trong `anh/`. Grading.Worker đã xử lý submission 2501 với score=8 và phát submission.graded. Các ca phá thử trong bảng dưới chưa có minh chứng thực nghiệm tương ứng; không xem các dự đoán đó là kết quả đã chạy.

## Ảnh minh chứng hiện có

| Nội dung | Ảnh |
|---|---|
| B1 — Overview, hostname theo MSSV | ![Overview](anh/RabbitMQ_B1_Overview.png) |
| B3 — Ba binding của demo.events | ![Bindings](anh/RabbitMQ_B3_Bindings.png) |
| B5 — Connections có Worker và Notification.Api | ![Connections](anh/RabbitMQ_B5_Connections.png) |
| Danh sách hàng đợi | ![Queues](anh/RabbitMQ_Queues.png) |
| Chi tiết hàng đợi notification | ![Notification queue](anh/RabbitMQ_NotificationQueue.png) |

Bổ sung [ảnh terminal B1](anh/B1_Terminal.png) có hostname, ping và commit. Các ảnh terminal gốc của buổi thực hành cũng được giữ trong `anh/` với tên theo thời gian chụp; chưa thay thế bộ ảnh B2/B4/B6/B7 và PT1–PT4 theo tiêu chí.

## Ba câu giải thích

1. **Vì sao dùng topic exchange thay vì gửi chung một queue?** Queue công việc chia job cho các worker; topic exchange sao chép sự kiện sang mỗi queue có binding phù hợp. Notification và Analytics có queue riêng nên cùng nhận một sự kiện, không tranh nhau lấy tin.
2. **Vì sao publish kết quả trước ACK job?** Nếu ACK trước rồi worker sập, job đã mất nhưng kết quả chưa phát. Publish có confirms trước ACK giảm nguy cơ mất kết quả; vẫn có khả năng giao lại khi sập giữa hai thao tác nên bên nhận cần idempotency.
3. **Vì sao Submission.Api vẫn Processing sau khi chấm?** Worker chỉ phát sự kiện, không gọi ngược API. Trong bản bài học, API chưa có subscriber cập nhật trạng thái; kết quả được lưu tại Notification.Api và gửi SignalR. Muốn cập nhật API thì thêm queue subscriber riêng như phần thảo luận bên dưới.

## Phá thử: ghi dự đoán trước, thực tế sau khi chạy

| Ca | Dự đoán | Thực tế tự ghi | Giải thích |
|---|---|---|---|
| PT1 | order.* không nhận order.created.v2; order.# nhận | Chưa chạy — ảnh PT1.png | Routing key có 3 từ; * chỉ khớp đúng một từ sau order, # khớp không hoặc nhiều từ. |
| PT2 | Worker vẫn chấm; Notification tắt thì Ready tăng 2, Consumers=0; bật lại nhận cả hai | Chưa chạy — PT2a.png, PT2b.png | Queue và binding đã tồn tại, durable/non-exclusive/non-auto-delete. Queue giữ tin dù consumer tắt. Khác phát trước khi queue/binding được tạo: exchange không lưu tin. |
| PT3 | Worker báo đã phát, client timeout sau 15 giây | Chưa chạy — PT3.png | submission.grade không khớp binding submission.graded. mandatory=false nên publish có thể thành công dù không route được; confirms xác nhận broker tiếp nhận, không xác nhận subscriber nhận. |
| PT4a | Cùng ID: một lần Nhan, một lần Bo qua trung lap | Chưa chạy — PT4a.png | EventId đã có trong sổ RAM; vẫn ACK để broker xóa bản trùng. |
| PT4b | Tắt khối chống trùng: hai dòng Nhan cùng ID | Chưa chạy — PT4b.png | Giao lại là bình thường trong at-least-once. Nếu không idempotent có thể ghi nhận thanh toán hoặc giao hàng hai lần. |

## Trả lời BT3

Không `requeue:true` khi ghi file thất bại vì lỗi đường dẫn/quyền/đĩa thường vẫn còn ở lần nhận tiếp theo. Requeue liên tục tạo vòng lặp nóng, tốn tài nguyên và cản tin khác. Bài này NACK `requeue:false`; chưa cấu hình dead-letter exchange nên broker loại bỏ tin đó. Trong hệ thống thật dùng DLQ, cảnh báo và cơ chế thử lại có giới hạn. Một dòng JSONL cho mỗi lần nhận hợp lệ ghi thành công, không bảo đảm duy nhất theo SubmissionId.

## Câu hỏi mở rộng

Muốn Submission.Api cập nhật Processing → Graded mà worker không gọi API: thêm một subscriber với **queue bền riêng** bind `submission.graded`, cập nhật kho trạng thái theo SubmissionId rồi ACK. Không dùng chung queue với Notification.Api vì hai consumer sẽ chia nhau tin. Bản nộp giữ GET Processing như ca 4 trong đề; phần này là phương án thảo luận.

## Hạn chế bản học tập

Các kho trạng thái, sổ chống trùng và bộ đếm nằm trong RAM; API khởi động lại thì ID bắt đầu từ 2501, có thể trùng ID cũ còn trong notification/queue. Hai thao tác gửi job và sự kiện received chưa nguyên tử; hệ thống thật cần transactional outbox. Kết nối SignalR sau POST có một khoảng đua khi vào nhóm; worker trì hoãn 2 giây theo đề giúp dễ demo, không phải bảo đảm giao thông báo. SignalR không lưu push cho client offline; có endpoint GET để đọc lại kết quả. RabbitMQ dùng guest/guest cho máy cục bộ.

## Nộp bài

Nộp mã nguồn và ảnh trong `<Họ tên - MSSV>/Bai7/` bằng PR mới, tiêu đề `Bai7 - dtc235200025 - Hoàng Tiến Anh`. Chỉ thay đổi thư mục sinh viên của mình. Không đưa `bin/`, `obj/`, `.vs/`, `.tools/` vào Git. File hướng dẫn chạy riêng đã được bỏ; các lệnh cần thiết nằm ngay trong README này.

Các thay đổi được chia thành commit theo từng phần: cấu hình/contracts PubSub → publisher → subscriber → contracts/API EduSubmit → worker → notification/SignalR/JSONL → client/analytics → kiểm thử/ảnh/README. Đây là các nhóm thay đổi của bản nộp hiện tại, không giả lập lịch sử lập trình trước đó.
