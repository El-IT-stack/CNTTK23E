# Bài 7 – Event-driven và Pub/Sub với RabbitMQ

**MSSV:** `dtc245200107`  
**Họ tên:** Hoàng Thị Kiều Anh.

Phạm vi gồm `PubSubDemo` (topic exchange, publisher và ba subscriber) và `EventDrivenNotificationSystem` (REST submission, worker chấm nền, event `submission.graded`, Notification API và SignalR client). Tên kết nối, EventId và mã bài nộp lấy từ MSSV. Theo công thức trong PDF, mã bài đầu tiên là `0107 × 100 + 1 = 10701`.

## Yêu cầu

- .NET SDK 10; RabbitMQ.Client 7.2.2; Docker Desktop nếu chạy RabbitMQ bằng container.
- Khởi chạy broker trong PowerShell và giữ terminal mở:

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200107 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Management UI: `http://localhost:15672` (`guest` / `guest`). Dừng broker bằng Ctrl+C tại terminal trên.

## Build

Chạy từ thư mục `Bai7`:

```powershell
dotnet build .\PubSubDemo\PubSubDemo.slnx
dotnet build .\EventDrivenNotificationSystem\EventDrivenNotificationSystem.slnx
```

Kết quả thực tế ngày 2026-12-23: cả hai build thành công, mỗi solution **0 warning, 0 error**.

## PubSubDemo

Ba project nằm trong `PubSubDemo/src`: `EventContracts`, `EventPublisher`, `EventSubscriber`. Exchange `demo.events` là topic; routing keys: `order.created`, `order.paid`, `order.shipped`, `user.registered`, `user.updated`.

Mở các terminal từ `Bai7/PubSubDemo`:

```powershell
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
dotnet run --project src/EventPublisher
```

Publisher mặc định phát 5 event: subscriber `order.*` nhận 3, `user.*` nhận 2, `#` nhận 5. Chế độ bổ sung: `dotnet run --project src/EventPublisher -- dup` phát cặp EventId trùng để quan sát bỏ qua trùng; `v2` gửi event có trường mở rộng; `<routing-key> <count>` phát theo key chỉ định. Subscriber chỉ ACK sau khi deserialize và xử lý; JSON sai bị NACK không requeue. Tham số `exclusive` (thứ hai) tạo queue exclusive, ví dụ `dotnet run --project src/EventSubscriber -- "order.*" exclusive`.

## EduSubmit 7.3

Từ `Bai7/EventDrivenNotificationSystem`, chạy bốn terminal:

```powershell
dotnet run --project src/Notification.Api
dotnet run --project src/Submission.Api
dotnet run --project src/Grading.Worker
dotnet run --project src/Submission.RealtimeClient
```

API chạy cổng 5200, Notification API cổng 5300. Realtime client đăng ký SignalR trước khi POST, theo dõi mã bài trả về và in kết quả. Có thể chạy tám ca HTTP trong `requests.http` bằng VS Code REST Client. Ca 3 tạo ID `10701` khi API vừa khởi động; các request 4 và 5 dùng `@id`, nên cập nhật giá trị theo `submissionId` trong phản hồi ca 3 nếu đã gửi nhiều bài trong cùng tiến trình. Ca 8 cố ý có JSON lỗi và phải trả 400.

## Kết quả kiểm thử

| Hạng mục | Kết quả thực tế |
|---|---|
| Build PubSubDemo | Đạt, 0 warning / 0 error |
| Build EventDrivenNotificationSystem | Đạt, 0 warning / 0 error |
| Submission.Api health `/` | Đạt, HTTP 200 trên cổng kiểm thử cục bộ 55201 |
| Submission.Api GET submission không tồn tại | Đạt, HTTP 404 |
| Submission.Api POST JSON hỏng | Đạt, HTTP 400 sau khi thêm xử lý lỗi body JSON |
| Chạy publisher/subscriber và RabbitMQ | Đã chạy: publisher phát 5; `order.*` nhận 3, `user.*` nhận 2, `#` nhận 5 |
| SignalR end-to-end | Đã chạy: client theo dõi `10701` trước khi nộp; worker chấm 8; Notification.Api nhận event; client nhận `Graded`, 8/10 |
| Tám ca `requests.http` | Chưa chạy đủ tám ca trong REST Client |
| PT1 | Đã chạy: `order.*` nhận 0, `order.#` nhận 5 event `order.created.v2` |
| PT4a/PT4b | Đã chạy: bật chống trùng xử lý một lần/EventId; tạm tắt thì xử lý hai lần/EventId; mã đã khôi phục và build lại |
| PT2/PT3 | Chưa chạy |

### Kịch bản phá thử PT1–PT4

Kết quả thực tế của PT1 và PT4 đã ghi dưới đây. Các ca còn lại chưa chạy.

| Ca | Thao tác cần thực hiện | Kết quả mong đợi theo PDF | Thực tế |
|---|---|---|---|
| PT1 | Đang chạy `order.*`, bật `order.#`, chạy `dotnet run --project src/EventPublisher -- order.created.v2` | `order.*` không khớp vì key có 3 từ; `order.#` khớp và nhận event | `order.*` nhận 0; `order.#` nhận 5 |
| PT2a | Dừng `order.*`, publish một event order, mở lại subscriber | Queue non-durable/exclusive cũ biến mất; subscriber mới chỉ nhận event mới | Chưa chạy |
| PT2b | Dừng Notification API, nộp hai bài, kiểm tra queue rồi bật API lại | Trước khi bật: Ready=2, Consumers=0; sau khi bật, log nhận submission 10701 và 10702 | Đã chạy |
| PT3 | Tạm đổi worker routing key thành `submission.grade`, chạy client, chờ 15 giây, rồi khôi phục code | Worker publish không lỗi nhưng key không match notification binding; client không nhận SignalR event | Chưa chạy |
| PT4a/PT4b | Chạy subscriber `order.*`, publisher `dup`; lặp lại sau khi tạm tắt khối idempotency | PT4a: nhận một lần và bỏ qua bản trùng. PT4b: hai delivery cùng EventId được xử lý/in hai lần | Đúng mong đợi: ba EventId order nhận một lần và bỏ qua bản trùng ở PT4a; mỗi ID in hai lần ở PT4b. Đã khôi phục code. |

## Ảnh minh chứng

Thư mục `anh/` được để trống có chủ ý; không tạo ảnh giả hoặc file ảnh rỗng. Các ảnh dưới đây cần chụp từ màn hình chạy thật theo bố cục và nội dung trong PDF:

### Trạng thái sau lần chụp gần nhất

`B4.png` là ảnh chụp từ terminal máy khách thật, hiển thị đăng ký SignalR trước khi nộp, submission `10701` và kết quả `Graded`, điểm `8/10`. Các tệp có hậu tố `-log.png` là ảnh terminal có script hiển thị tiêu đề hỗ trợ; không dùng chúng thay cho ảnh nộp chính theo tiêu chí PDF.

Các ảnh chính `B1.png`, `B2.png`, `B3.png`, `B5.png`, `B6.png`, `PT1.png`, `PT2a.png`, `PT2b.png`, `PT3.png`, `PT4a.png`, `PT4b.png`, `B7.png` chưa đạt đầy đủ bố cục yêu cầu. `Analytics.Worker` chưa được triển khai nên `B7.png` chưa thể chụp trung thực.

- `B1.png`: Docker command có `rmq-dtc245200107` và Management Overview.
- `B2.png`, `B3.png`: ba subscriber cùng publisher, các số nhận 3/2/5 và trạng thái queue/binding.
- `B4.png`, `B5.png`: Realtime client nhận SignalR và Notification API log event đã lưu/gửi.
- `B6.png`: REST Client với ca 5 trả Graded, mã bài theo MSSV.
- `PT1.png`, `PT2a.png`, `PT2b.png`, `PT3.png`, `PT4a.png`, `PT4b.png`: thao tác phá thử, queue/log và kết quả quan sát tương ứng.

## Git

Workspace hiện tại không phải Git repository (`git status` ở thư mục gốc báo không có repository); không tạo repository hoặc commit vào repository lồng thuộc bài khác. Vì vậy chưa có nhánh hay commit Bài 7. Các thay đổi chỉ nằm trong `Bai7/`.
