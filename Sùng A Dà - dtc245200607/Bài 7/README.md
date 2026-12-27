# Bài 7 – Event-driven và pub/sub

MSSV: `dtc245200607`

## Thành phần đã làm

- `PubSubDemo`: topic exchange `demo.events`, publisher, subscriber `order.*`, `user.*`, `#`, ack, idempotency và chế độ `dup`/`v2`/routing key tùy chọn.
- `EventDrivenNotificationSystem`: API nộp bài cổng 5200, grading worker, exchange event `edusubmit.submission.events`, Notification.Api cổng 5300, máy khách SignalR.
- `Analytics.Worker` (BT1): hàng đợi bền riêng, bind `submission.*`, đếm event nhận và event chấm.
- BT3: Notification.Api append từng event vào `notifications.jsonl`; nếu ghi file lỗi thì nack với `requeue:false`. Requeue liên tục khi storage vẫn lỗi sẽ tạo vòng lặp vô hạn, gây tải thêm và giữ các event sau đó lại.
- `EventDrivenNotificationSystem/requests.http`: 8 ca REST theo hướng dẫn.

## Build và ca đã chạy

Đã build trên .NET 10.0.402. Cả hai solution build thành công, 0 warning, 0 error:

```powershell
dotnet build PubSubDemo/PubSubDemo.slnx
dotnet build EventDrivenNotificationSystem/EventDrivenNotificationSystem.slnx
```

RabbitMQ chạy với hostname `rmq-dtc245200607`.

| Ca | Kết quả quan sát |
|---|---|
| P3-4 | Tạm đổi loại exchange thành fanout; RabbitMQ trả 406 `PRECONDITION_FAILED` vì exchange hiện hữu là topic. Đã khôi phục topic. |
| P3-5 | Khi tắt broker, publisher báo `BrokerUnreachableException`. Broker đã được khởi động lại. |
| P4 | Publish đủ 5 event lúc chưa có subscriber; không có queue nhận, message bị bỏ. |
| P5/P6 | `order.*`, `user.*`, `#` nhận lần lượt 3, 2, 5 event; cùng EventId xuất hiện ở nhiều subscriber. |
| P7 / PT4a | `dup` phát cùng EventId hai lần; subscriber idempotent xử lý một lần, lần hai in `Bo qua trung`. |
| PT4b | Tạm bỏ khối idempotency; subscriber in hai dòng `Nhan` cho cùng EventId. Đã khôi phục code và build lại. |
| PT1 | `order.*` không nhận `order.created.v2`; `order.#` và `#` nhận. |
| PT2 | Tắt Notification.Api rồi gửi hai bài; RabbitMQ giữ 2 event trong queue durable với 0 consumer. Bật lại, service nhận cả hai. |
| PT3 | Tạm đổi routing key thành `submission.grade`; worker chấm nhưng máy khách hết thời gian chờ. Đã khôi phục routing key đúng. |
| E7/E8 | Submission `60701` trả 202; sau khoảng 2 giây worker chấm điểm 8 và client nhận `SubmissionGraded` qua SignalR. |
| BT1 | Analytics in `submission.received` rồi `submission.graded`, thống kê đạt 1 bài nhận/1 bài chấm. |
| BT3 | Notification.Api ghi event graded vào `notifications.jsonl`; GET notification trả 200, trạng thái Graded. |
| REST 1, 2, 4, 5, 6, 7, 8 | Health trả 200; status là Processing; notification là Graded/score 8; ID lạ trả 404; body sai trả 400. Ca 3 đã chạy qua máy khách realtime và trả 202. |

## Chạy RabbitMQ

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200607 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

## Chạy ứng dụng

Chạy từng lệnh ở terminal riêng:

```powershell
dotnet run --project PubSubDemo/src/EventSubscriber -- "order.*"
dotnet run --project PubSubDemo/src/EventSubscriber -- "user.*"
dotnet run --project PubSubDemo/src/EventSubscriber -- "#"
dotnet run --project PubSubDemo/src/EventPublisher
```

```powershell
dotnet run --project EventDrivenNotificationSystem/src/Submission.Api
dotnet run --project EventDrivenNotificationSystem/src/Notification.Api
dotnet run --project EventDrivenNotificationSystem/src/Grading.Worker
dotnet run --project EventDrivenNotificationSystem/src/Submission.RealtimeClient
# Bài cộng điểm BT1:
dotnet run --project EventDrivenNotificationSystem/src/Analytics.Worker
```

## Kiểm kê ảnh và mục còn thiếu

Các ảnh hiện có trong `anh`:

- `p1-1.png`: build solution PubSubDemo và kiểm tra số project = 3.
- `p1-2.png`: hiện đủ ba project trong PubSubDemo.slnx.
- `p2-1,p-2-2,p-2-3.png`: ba kết quả hợp đồng/MSSV, routing key = 5, EventId.
- `p3-1.png`: publisher khai báo exchange topic.
- `p3-2.png`: Exchange `demo.events`, type topic, durable.
- `p4-3.png`: ảnh terminal publisher phát đủ 5 event (bằng chứng P4-1); ảnh RabbitMQ Queues trống chưa được lưu vào thư mục `anh`. Kết luận P4-3 được ghi bên dưới.

Hướng dẫn yêu cầu bộ ảnh nộp `B1.png`–`B6.png`, `B7.png` (bài cộng điểm) và ảnh phá thử `PT1.png`, `PT2a.png`, `PT2b.png`, `PT3.png`, `PT4a.png`, `PT4b.png`. Các tệp đó hiện chưa có trong `anh`. Ảnh gửi trong chat chưa được lưu vào thư mục này.

Các ca P7-2 và P7-3 đã được chạy kiểm chứng: `-- v2` giữ routing key `order.created`, subscriber nhận Version 2.0 và bỏ qua trường Priority lạ; chạy subscriber `order.*` lần hai nhận `RESOURCE_LOCKED` do queue exclusive. Chưa có ảnh chụp hai ca này.

Lịch sử Git local có commit riêng cho B0, từng bước P1–P7, từng bước E1–E9 và BT1. Tài liệu cùng ảnh minh chứng được commit riêng sau các bước triển khai.## Gợi ý E6-5

Để Submission.Api đổi trạng thái Processing → Graded mà worker không gọi API, thêm subscriber riêng trong Submission.Api, bind `submission.graded`, rồi cập nhật kho/CSDL theo SubmissionId. Worker chỉ phát event. Trong bài hiện tại, Submission.Api lưu trạng thái Processing trong bộ nhớ và Notification.Api lưu kết quả Graded.




