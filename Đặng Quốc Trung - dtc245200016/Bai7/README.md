# Bài thực hành 7 — Đặng Quốc Trung (dtc245200016)

## Mục tiêu và cách chạy

Bài này minh họa RabbitMQ topic exchange, work queue chấm bài, sự kiện chấm xong và thông báo SignalR. Cần .NET 10 và Docker Desktop. Khởi động broker:

```powershell
docker run -d --name edusubmit-rabbitmq --hostname rmq-dtc245200016 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Mở `http://localhost:15672` bằng `guest/guest`. Trong `PubSubDemo`, chạy ba subscriber với `order.*`, `user.*`, `#`, rồi chạy publisher. Publisher hỗ trợ `dup`, `v2`, routing key và số lượng. Trong `EventDrivenNotificationSystem`, chạy lần lượt `Submission.Api`, `Notification.Api`, `Grading.Worker`, rồi `Submission.RealtimeClient`; hai API nghe ở 5200 và 5300.

```mermaid
flowchart LR
  C[REST client] --> A[Submission.Api]
  A --> Q[grading.jobs queue]
  Q --> W[Grading.Worker]
  W --> X[submission.events topic exchange]
  X --> N[Notification.Api queue]
  N --> H[SignalR hub]
  H --> C
```

Work queue có nhiều worker cùng chia công việc từ một queue. Pub/sub chép cùng sự kiện tới từng queue đã bind với exchange. Publisher không cần biết subscriber nào tồn tại. Routing key là chủ đề khi phát; binding là mẫu đăng ký của queue. `*` khớp đúng một từ, `#` khớp không hoặc nhiều từ. ACK xác nhận xử lý thành công; NACK từ chối tin. Durable giữ định nghĩa queue hoặc exchange sau broker restart; exclusive dành riêng cho kết nối; autoDelete xóa queue khi không còn consumer/kết nối. EventId cho phép bỏ qua sự kiện giao lại; kho EventId trong RAM mất khi tiến trình tắt. Trường mới trong JSON như Priority được subscriber cũ bỏ qua, nên v2 vẫn đọc được.

Publisher phát tin vào exchange; exchange dùng routing key và binding để chuyển bản sao đến từng queue phù hợp; subscriber đọc từ queue của mình. Trong EduSubmit, yêu cầu REST tạo job trong work queue, worker chấm và phát sự kiện lên topic exchange, Notification.Api nhận sự kiện rồi gửi SignalR cho đúng nhóm bài nộp. Queue bền giữ tin khi dịch vụ tạm dừng nếu queue đã được tạo và bind; exchange không tự lưu tin chưa có queue nhận.

## Dự đoán phá thử (ghi trước khi chạy)

| Ca | Thao tác | Dự đoán |
|---|---|---|
| PT1 | `order.*` và `order.#`, phát `order.created.v2` | `order.*` không nhận; `order.#` nhận 1 tin. |
| PT2 | Tắt Notification.Api sau khi queue đã bind, nộp 2 bài | Queue thông báo Ready=2, Consumers=0; khi bật lại cả hai được nhận và Ready=0. |
| PT3 | Tạm đổi routing key worker thành `submission.grade` | Worker chấm nhưng queue thông báo không nhận; client timeout sau 15 giây. |
| PT4 | Phát dup với và không có `TryAdd` | Có `TryAdd`: xử lý một lần; bỏ `TryAdd`: xử lý hai lần cùng EventId. |

## Kết quả phá thử

| Ca | Kết quả thực tế | Giải thích | Ảnh |
|---|---|---|---|
| PT1 | Phát `order.created.v2` với EventId `EVT-0016-2f35d3`: `order.#` nhận, `order.*` không nhận. | `*` chỉ khớp một từ sau `order`; `#` khớp nhiều từ. | [PT1](anh/PT1.png) |
| PT2 | Tắt Notification.Api, nộp bài 1601 và 1602: Ready=2, Consumers=0. Bật lại, cả hai được nhận, Ready=0 và Consumers=1. | Queue durable đã bind trước nên giữ bản sao sự kiện khi dịch vụ tắt. | [PT2a](anh/PT2a.png), [PT2b](anh/PT2b.png) |
| PT3 | Tạm sửa thành `submission.grade`: worker chấm bài 1606, client timeout sau 15 giây. Ảnh thể hiện diff thực tế; mã đã khôi phục. | Routing key sai không khớp binding `submission.graded`; exchange không giữ tin không có queue nhận. | [PT3](anh/PT3.png) |
| PT4 | Bật chống trùng: `EVT-0016-412958` được xử lý một lần, lần sau bỏ qua. Tạm vô hiệu `TryAdd`: `EVT-0016-b33707` được xử lý hai lần. Mã đã khôi phục và build lại. | Giao lại tin có thể gây tính tiền hai lần nếu nghiệp vụ thanh toán thiếu idempotency. | [PT4a](anh/PT4a.png), [PT4b](anh/PT4b.png) |

Kho chống trùng trong RAM chỉ có hiệu lực trong một tiến trình; khi khởi động lại, các EventId cũ bị quên. Hệ thống thực tế cần lưu khóa nghiệp vụ bền trong cơ sở dữ liệu và xử lý cùng giao dịch với nghiệp vụ.

## Kết quả PubSubDemo theo bước

| Bước | Kết quả đã chạy |
|---|---|
| P0 | Docker Desktop 29.10.2 chạy; container `edusubmit-rabbitmq` dùng hostname `rmq-dtc245200016`, cổng 5672 và 15672. |
| P1 | Solution có đúng 3 project, build thành công. |
| P2 | In đúng MSSV, 5 routing key và mã `EVT-0016-...`. |
| P3 | Exchange `demo.events` là topic durable; khai báo fanout trả 406; tắt broker trả BrokerUnreachableException; khởi động lại chạy thành công. |
| P4 | Publisher phát 5 sự kiện; khi chưa có queue, broker không lưu sự kiện. |
| P5 | `order.*` Ready=3 và `#` Ready=5, Consumers=0; đóng kết nối thì queue exclusive autoDelete biến mất. |
| P6 | `order.*` nhận 3, `user.*` nhận 2, `#` nhận 5; cùng EventId xuất hiện ở các bản sao; Ready và Unacked về 0. |
| P7 | Dup được ACK và bỏ qua lần hai; v2 có Priority được đọc; subscriber thứ hai cùng queue gặp RESOURCE_LOCKED. |

## Kết quả EduSubmit theo bước

| Bước | Kết quả đã chạy |
|---|---|
| E1 | Solution ban đầu có 5 project, API ở 5200/5300, build thành công. |
| E2 | Hợp đồng chung có MSSV và SubmissionIdBase=1600. |
| E3 | POST đầu tiên trả 202, id=1601 và Processing; GET 200, mã không có 404, JSON hỏng 400; job Ready=1 khi chưa có worker. |
| E4 | Worker chấm bài 1601 được 6 điểm sau 2 giây, ACK; API vẫn Processing. |
| E5 | Worker phát `submission.graded` lên topic exchange; khi chưa có binding, sự kiện không được giữ. |
| E6 | Notification.Api trả 404 trước khi chấm, 200 Graded sau khi chấm; queue thông báo durable, binding đúng và ACK. |
| E7 | SignalR negotiate trả 200; GET hub trực tiếp trả 400. |
| E8 | Client nhận 202 rồi nhận điểm qua SignalR sau khoảng 2 giây; khi worker dừng, chờ đủ 15 giây rồi timeout. |
| E9 | Tám ca REST và ca negotiate chạy thật với id=1606; mã HTTP lần lượt: 200, 200, 202, 200, 200, 404, 404, 400, 200. |

| Ca REST Client | Thao tác | Kết quả thực tế |
|---|---|---|
| 1 | GET Submission.Api `/` | 200 |
| 2 | GET Notification.Api `/` | 200, có MSSV |
| 3 | POST `/api/submissions` | 202, Processing, trả SubmissionId thực tế |
| 4 | GET bài vừa nộp từ Submission.Api | 200, Processing |
| 5 | GET thông báo từ Notification.Api | 200, Graded và score |
| 6 | GET thông báo mã không tồn tại | 404 |
| 7 | GET bài nộp mã không tồn tại | 404 |
| 8 | POST JSON hỏng | 400 |
| 9 bổ sung | POST SignalR negotiate | 200 |

`requests.http` dùng biến phản hồi của request có tên `submit` để lấy SubmissionId thực tế. Nếu chạy riêng ca 4 hoặc 5 trước ca 3, cần chạy ca 3 trước để biến này có giá trị. Các ca trong bảng đã được chạy bằng HTTP trên localhost. Ảnh REST Client ca 5 cho bài 1605 có HTTP 200, `Graded` và score=6.

## BT1 và BT3

BT1 thêm Analytics.Worker với queue durable riêng, bind cả `submission.received` và `submission.graded`. Submission.Api phát sự kiện nhận bài sau khi đưa job vào queue. Thử bài 1601: cả hai sự kiện cùng SubmissionId, thống kê tăng từ 1/0 lên 1/1. Worker chấm và Notification.Api không cần thay đổi để thêm Analytics.

BT3 ghi JSON của sự kiện đã nhận vào `src/Notification.Api/notifications.jsonl` bằng `File.AppendAllTextAsync` trước khi lưu thông báo và ACK. Thử ghi thành công với bài 1602 và 1604. Thử đường dẫn log trỏ vào thư mục: phát sinh `UnauthorizedAccessException` cho bài 1603, Notification.Api trả 404 và queue không giữ lại tin do `BasicNackAsync(requeue: false)`. Không dùng `requeue: true` ở đây vì lỗi đường dẫn cố định sẽ khiến cùng tin lỗi được giao lặp vô hạn. Dữ liệu JSONL phát sinh được bỏ qua bởi `.gitignore`.

Để Submission.Api cũng trả trạng thái Graded mà worker không gọi trực tiếp API, có thể thêm một subscriber riêng của Submission.Api vào `submission.graded`, dùng queue riêng và cập nhật kho trạng thái khi nhận sự kiện. Bài chính giữ trạng thái Processing theo yêu cầu kiểm thử E6/E9. Với hệ thống thật, trạng thái và khóa chống trùng nên lưu bền trong cơ sở dữ liệu.

Sau khi khôi phục mã PT3 và PT4b, cả hai solution build thành công với NuGetAudit mặc định. Có cảnh báo `NU1900` vì môi trường không truy cập được chỉ mục `https://api.nuget.org/v3/index.json` để lấy dữ liệu lỗ hổng; đây không phải kết quả kiểm toán gói thành công. Build với `-p:NuGetAudit=false` cho 0 warning và 0 error ở cả hai solution, nhưng không thay thế được việc kiểm toán gói. `dotnet test` trả mã 0 nhưng hai solution không có project test. Kiểm tra chạy thật sau khi khôi phục: hai API trả HTTP 200, client nộp bài 1601 và nhận SignalR `score=8`. Đợt rà soát cuối chạy lại PubSubDemo 3/2/5, dup (một lần xử lý, một lần bỏ qua), v2 (được nhận); REST 9 ca đạt 200/200/202/200/200/404/404/400/200 với bài 1603. BT1 nhận cả hai sự kiện của bài 1604. BT3 dùng đường dẫn log là một thư mục cho bài 1605, ghi file lỗi, thông báo trả 404 và queue không giữ tin.

## Ảnh minh chứng

Ảnh chụp trực tiếp từ desktop Windows khi các chương trình, VS Code và RabbitMQ Management đang chạy. Mỗi ảnh ghi lại đường dẫn thư mục sinh viên, MSSV và HEAD thật tại thời điểm chụp: `507be20e` ở loạt ảnh ban đầu, `04a27946` ở hai ảnh PT2 chụp lại khi rà soát. Commit chứa ảnh được tạo sau thời điểm chụp.

### Docker và PubSubDemo

Docker, hostname broker và RabbitMQ Overview: ![B1 Docker và RabbitMQ Overview](anh/B1.png)

Bốn terminal Publisher và ba subscriber, số tin nhận lần lượt 3/2/5: ![B2 Publisher và subscriber](anh/B2.png)

Topic exchange `demo.events` với ba binding: ![B3 demo.events bindings](anh/B3.png)

### EduSubmit

Bốn chương trình chạy và client nhận SignalR: ![B4 EduSubmit SignalR](anh/B4.png)

RabbitMQ Connections của Grading.Worker và Notification.Api: ![B5 RabbitMQ Connections](anh/B5.png)

VS Code REST Client ca 5, HTTP 200 `Graded`, score=6: ![B6 REST Client](anh/B6.png)

Analytics.Worker nhận `submission.received` và `submission.graded`: ![B7 Analytics.Worker](anh/B7.png)

### Phá thử

`order.*` và `order.#` với key `order.created.v2`: ![PT1 topic matching](anh/PT1.png)

Notification.Api tắt, Ready=2 và Consumers=0: ![PT2a queue khi API tắt](anh/PT2a.png)

Notification.Api bật lại, nhận hai sự kiện và Ready=0: ![PT2b queue khi API bật lại](anh/PT2b.png)

Routing key tạm thời sai, worker vẫn chấm nhưng client timeout; diff hiển thị ở dưới: ![PT3 routing key sai](anh/PT3.png)

Chống trùng đang bật: ![PT4a chống trùng](anh/PT4a.png)

Tạm vô hiệu chống trùng, xử lý hai lần cùng EventId; diff hiển thị bên phải: ![PT4b tắt chống trùng](anh/PT4b.png)

**Cần sinh viên tự đọc và xác nhận có thể giải thích:** vì sao publisher không khai báo queue, khác nhau giữa work queue và pub/sub, vì sao publish trước ACK, giới hạn chống trùng trong RAM, hậu quả xử lý thanh toán hai lần, và cách Submission.Api nhận trạng thái Graded bằng subscriber riêng.
