# Bài 7 – Event-driven và Pub/Sub với RabbitMQ

**Môn học:** Phát triển ứng dụng phân tán
**Sinh viên:** Sìn Văn Cương
**MSSV:** `dtc245200041`
**Nền tảng:** .NET 10, RabbitMQ 3 Management, Docker Desktop

README này mô tả cách chạy và kiểm thử hai phần hiện có trong repository: `PubSubDemo` và `EventDrivenNotificationSystem`. Mã nguồn được xây dựng theo hướng dẫn Bài 7; các lệnh bên dưới dùng Windows PowerShell.

## 1. Mục tiêu và luồng xử lý

Bài làm minh họa hai mô hình nhắn tin:

- **Work queue (Bài 6):** một job trong hàng đợi được một worker nhận xử lý.
- **Pub/Sub (Bài 7):** publisher phát sự kiện vào topic exchange; các subscriber có hàng đợi riêng nhận bản sao theo binding pattern. Publisher không cần biết ai đang nhận.

Trong EduSubmit, luồng chính là:

1. `Submission.Api` nhận bài, tạo mã bài nộp và gửi job vào hàng đợi `edusubmit.grading.jobs`, sau đó trả `202 Accepted`.
2. `Grading.Worker` lấy job, chấm điểm, phát sự kiện `submission.graded` vào exchange `edusubmit.submission.events`, rồi ACK job.
3. `Notification.Api` nhận sự kiện, lưu thông báo trong bộ nhớ và gửi SignalR event `SubmissionGraded` đến nhóm đang theo dõi bài nộp.
4. `Submission.RealtimeClient` gửi bài qua REST và đợi kết quả qua SignalR.

> Exchange chỉ chuyển tiếp sự kiện tới các hàng đợi đã bind; exchange không lưu giữ sự kiện. Hàng đợi thông báo của EduSubmit là durable, nhưng dữ liệu ứng dụng hiện lưu trong RAM và RabbitMQ đang chạy với tùy chọn `--rm`.

## 2. Cấu trúc repository

```text
Bai7/
├── PubSubDemo/
│   ├── PubSubDemo.slnx
│   └── src/
│       ├── EventContracts/
│       ├── EventPublisher/
│       └── EventSubscriber/
├── EventDrivenNotificationSystem/
│   ├── EventDrivenNotificationSystem.slnx
│   ├── requests.http
│   └── src/
│       ├── EduSubmit.Contracts/
│       ├── Submission.Api/
│       ├── Grading.Worker/
│       ├── Notification.Api/
│       └── Submission.RealtimeClient/
├── anh/
└── README.md
```

### Vai trò các project

| Project | Vai trò |
|---|---|
| `EventContracts` | Hợp đồng sự kiện, exchange và routing key dùng chung cho PubSubDemo |
| `EventPublisher` | Phát sự kiện vào topic exchange `demo.events` |
| `EventSubscriber` | Tạo hàng đợi riêng, bind theo pattern và nhận/ACK sự kiện |
| `EduSubmit.Contracts` | Các message, event, DTO và tên queue/exchange của EduSubmit |
| `Submission.Api` | API tiếp nhận bài và gửi grading job |
| `Grading.Worker` | Nhận job, chấm bài và phát `submission.graded` |
| `Notification.Api` | Nhận event, cung cấp REST GET và gửi SignalR |
| `Submission.RealtimeClient` | Client console gửi bài và chờ SignalR |

## 3. Yêu cầu và chuẩn bị

Cài đặt/khởi động:

- .NET SDK 10 (`dotnet --version`).
- Docker Desktop đang chạy.
- VS Code extension **REST Client** để chạy `requests.http`.

### 3.1 Bật RabbitMQ

Mở một terminal riêng và để terminal này chạy trong suốt buổi làm:

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200041 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Chờ RabbitMQ báo khởi động hoàn tất. Mở trang quản trị tại [http://localhost:15672](http://localhost:15672), đăng nhập bằng `guest` / `guest`. Trên trang Overview, hostname broker dự kiến là `rabbit@rmq-dtc245200041`.

Nếu báo cổng đang được sử dụng, kiểm tra container RabbitMQ cũ bằng `docker ps`, rồi dừng đúng container cũ trước khi chạy lệnh trên. Dừng broker bằng `Ctrl+C` ở terminal Docker; do có `--rm`, dữ liệu broker sẽ bị xóa khi container dừng.

### 3.2 Build hai solution

Từ thư mục `Bai7`:

```powershell
dotnet build .\PubSubDemo\PubSubDemo.slnx
dotnet build .\EventDrivenNotificationSystem\EventDrivenNotificationSystem.slnx
```

Mỗi lệnh cần kết thúc không có lỗi build. Nếu build báo file đang được tiến trình khác sử dụng, dừng các chương trình đang chạy bằng `Ctrl+C` rồi build lại.

## 4. Phần A – PubSubDemo

### 4.1 Cách chạy theo từng bước

Mở terminal làm việc tại `PubSubDemo`:

```powershell
cd .\PubSubDemo
```

1. **Kiểm tra solution:** solution có ba project `EventContracts`, `EventPublisher`, `EventSubscriber`; chạy `dotnet build`.
2. **Kiểm tra hợp đồng:** `StudentInfo` chứa MSSV và `EventNames.Exchange` là `demo.events`. Năm routing key gồm `order.created`, `order.paid`, `order.shipped`, `user.registered`, `user.updated`.
3. **Khai báo exchange:** publisher và subscriber cùng khai báo `demo.events` kiểu topic. Hai bên phải thống nhất kiểu exchange.
4. **Phát sự kiện:** publisher mặc định phát năm sự kiện. Nếu chưa có subscriber/binding thì các sự kiện không được lưu ở exchange.
5. **Đăng ký subscriber:** mỗi pattern tạo một queue riêng và binding tương ứng.
6. **Nhận và ACK:** subscriber deserialize JSON, in sự kiện rồi ACK. Với ba subscriber chạy đồng thời, kết quả mong đợi là `order.*` nhận 3, `user.*` nhận 2, `#` nhận 5.
7. **Thử chống trùng và tương thích phiên bản:** chạy các chế độ `dup` và `v2` ở mục dưới.

### 4.2 Chạy ba subscriber và publisher

Mở bốn terminal, đều đứng trong `PubSubDemo`. Chạy ba subscriber trước:

```powershell
dotnet run --project .\src\EventSubscriber -- "order.*"
```

```powershell
dotnet run --project .\src\EventSubscriber -- "user.*"
```

```powershell
dotnet run --project .\src\EventSubscriber -- "#"
```

Ở terminal thứ tư, phát năm sự kiện:

```powershell
dotnet run --project .\src\EventPublisher
```

Kết quả mong đợi:

- `order.*`: nhận `order.created`, `order.paid`, `order.shipped` (3 sự kiện).
- `user.*`: nhận `user.registered`, `user.updated` (2 sự kiện).
- `#`: nhận cả 5 sự kiện.
- Cùng một event có thể xuất hiện ở nhiều subscriber với cùng `EventId`, vì exchange tạo bản sao tới các queue đã bind.

Subscriber hiện tại nhận và ACK ngay sau khi xử lý, vì vậy queue thường không còn tin ở trạng thái Ready. Muốn quan sát tin chờ trong queue như bước trung gian của tài liệu học, cần tạm chạy phiên bản subscriber chỉ khai báo/bind mà chưa gọi `BasicConsume`.

### 4.3 Các chế độ publisher và thử nghiệm

Chạy các lệnh sau từ `PubSubDemo`:

```powershell
# Phát một sự kiện order.created
dotnet run --project .\src\EventPublisher -- order.created

# Phát ba sự kiện cùng routing key
dotnet run --project .\src\EventPublisher -- order.created 3

# Phát routing key ba cấp: order.created.v2
dotnet run --project .\src\EventPublisher -- order.created.v2

# Gửi cùng một EventId hai lần; subscriber xử lý lần đầu và bỏ qua lần sau
dotnet run --project .\src\EventPublisher -- dup

# Phát event phiên bản 2.0 có thêm trường Priority
dotnet run --project .\src\EventPublisher -- v2
```

Lưu ý wildcard của topic exchange: `*` khớp đúng một từ, `#` khớp không hoặc nhiều từ. Vì vậy `order.created.v2` không khớp `order.*`, nhưng khớp `order.#` và `#`. Bộ nhớ EventId chống trùng của demo nằm trong RAM nên mất khi subscriber khởi động lại.

## 5. Phần B – EventDrivenNotificationSystem (EduSubmit 7.3)

### 5.1 MSSV và mã bài nộp

MSSV trong source hiện tại là `dtc245200041`. Bốn số cuối là `0041`, do đó mã bài nộp đầu tiên khi `Submission.Api` vừa khởi động là **4101**. Tệp `requests.http` hiện đã đặt `@id = 4101` và `studentId = dtc245200041`.

Nếu đổi MSSV, cập nhật `StudentInfo.cs` trong cả hai project contracts (`PubSubDemo` và `EventDrivenNotificationSystem`), đồng thời cập nhật `@id` và `studentId` trong `EventDrivenNotificationSystem/requests.http`.

### 5.2 Chạy các dịch vụ

Mở ba terminal từ thư mục `Bai7`, mỗi terminal chạy một lệnh tương ứng:

```powershell
cd .\EventDrivenNotificationSystem
dotnet run --project .\src\Submission.Api
```

```powershell
cd .\EventDrivenNotificationSystem
dotnet run --project .\src\Notification.Api
```

```powershell
cd .\EventDrivenNotificationSystem
dotnet run --project .\src\Grading.Worker
```

Xác nhận `Submission.Api` lắng nghe `http://localhost:5200`, `Notification.Api` lắng nghe `http://localhost:5300`, và worker báo đang nghe queue. Các dịch vụ cần RabbitMQ đang chạy trước khi khởi động.

### 5.3 Chạy client SignalR end-to-end

Sau khi ba dịch vụ trên sẵn sàng, mở terminal thứ tư:

```powershell
cd .\EventDrivenNotificationSystem
dotnet run --project .\src\Submission.RealtimeClient
```

Luồng thành công: client kết nối SignalR tới `Notification.Api`, gửi bài tới `Submission.Api`, tham gia nhóm theo mã bài nộp và nhận thông báo `SubmissionGraded` sau khoảng hai giây.

### 5.4 Kiểm thử REST bằng `requests.http`

Mở [requests.http](./EventDrivenNotificationSystem/requests.http) trong VS Code, chọn **Send Request** trên từng request. Giữ cả ba dịch vụ và RabbitMQ chạy. Gửi request 3 trước, đợi khoảng 2–3 giây rồi gửi request 5.

| Ca | Kiểm tra | Kết quả mong đợi |
|---:|---|---|
| 1 | `GET` Submission.Api `/` | `200 OK` |
| 2 | `GET` Notification.Api `/` | `200 OK`, có MSSV |
| 3 | `POST /api/submissions` | `202 Accepted`, trạng thái `Processing`, bài đầu là `4101` |
| 4 | `GET /api/submissions/4101` | `200 OK`, trạng thái `Processing` |
| 5 | `GET /api/submissions/4101/notifications` | Sau khi worker xử lý: `200 OK`, trạng thái `Graded` và có điểm |
| 6 | GET notification cho `99999` | `404 Not Found` |
| 7 | GET submission cho `99999` | `404 Not Found` |
| 8 | POST body JSON không hợp lệ | `400 Bad Request` |
| 9 | POST SignalR negotiate | `200 OK`, trả `connectionId` và các transport hỗ trợ |

**Ghi chú về ca 9:** nội dung `requests.http` hiện gọi `/hubs/submissions/negotiate?negotiateVersion=1`; đây là request negotiate SignalR và kết quả đúng là `200`. Ca JSON hỏng là ca 8. Mở trực tiếp URL hub trong trình duyệt không thay thế được bước negotiate và có thể trả `400`.

`Submission.Api` giữ trạng thái trong RAM và không subscribe event `submission.graded`, nên GET trạng thái ở API vẫn là `Processing` sau khi Notification.Api đã có kết quả. Kết quả `Graded` được đọc tại endpoint notifications hoặc gửi qua SignalR.

### 5.5 Quy tắc chấm điểm của worker

Điểm được tính theo độ dài nội dung sau khi trim:

| Độ dài câu trả lời | Điểm |
|---:|---:|
| Từ 80 ký tự | 10 |
| Từ 40 đến 79 ký tự | 8 |
| Từ 12 đến 39 ký tự | 6 |
| Dưới 12 ký tự | 3 |

## 6. Phá thử PT1–PT4

Thực hiện lần lượt từng phép thử, ghi **dự đoán trước khi chạy**, chụp ảnh, sau đó ghi kết quả và giải thích bằng nhận xét của mình. Luôn hoàn nguyên thay đổi tạm thời sau PT3/PT4.

| Ca | Thao tác | Điều cần quan sát |
|---|---|---|
| PT1 | Chạy subscriber `order.*` và `order.#`; phát `order.created.v2` | Subscriber nào nhận? Giải thích số từ trong routing key và khác biệt `*` / `#`. |
| PT2 | Dừng Notification.Api; gửi hai bài; xem queue; khởi động lại Notification.Api | Queue durable giữ event khi consumer tắt; khi bật lại, event được xử lý. |
| PT3 | Tạm đổi routing key trong `Grading.Worker` từ `submission.graded` thành `submission.grade`; chạy lại worker và client | Client không nhận thông báo trong thời hạn chờ; sau khi chụp ảnh, khôi phục routing key đúng. |
| PT4 | Phát `dup` khi chống trùng bật; sau đó comment khối `processedIds.TryAdd`, chạy lại và phát `dup` lần nữa | So sánh số lần xử lý cùng EventId và giải thích hậu quả nếu một nghiệp vụ như thanh toán bị thực thi hai lần. Bỏ comment để phục hồi chống trùng. |

### Kết quả thực nghiệm (chạy ngày 23/12/2026)

| Ca | Dự đoán theo hướng dẫn | Kết quả thực tế | Giải thích |
|---|---|---|---|
| PT1 | `order.*` không nhận `order.created.v2`; `order.#` nhận một event. | Publisher phát `EVT-0041-0d1d4d` với key `order.created.v2`. Subscriber `order.#` in một dòng `Nhan`; `order.*` không in event. | `order.created.v2` có ba từ. `*` chỉ khớp đúng một từ sau `order`, còn `#` khớp không hoặc nhiều từ. |
| PT2 | Khi Notification.Api dừng, hai event chờ trong queue durable; bật lại dịch vụ thì queue được xử lý và trở về 0. | Đã gửi bài `4101` và `4102` khi Notification.Api dừng. RabbitMQ báo `messages_ready=2`, `consumers=0`. Sau khi khởi động lại, log Notification.Api nhận cả hai submission; queue về `messages=0`, `consumers=1`. | Queue durable và binding vẫn tồn tại khi consumer tắt, nên exchange chuyển event vào queue để xử lý sau. Khác với PubSubDemo, queue tạm/exclusive sẽ bị xóa khi subscriber dừng. |
| PT3 | Worker vẫn xử lý job nhưng client không nhận SignalR event trong 15 giây do routing key không khớp binding. | Tạm đổi routing key thành `submission.grade`. Worker chấm bài `4103` (score `8`) và in log phát event; client báo `Qua thoi gian cho thong bao SubmissionGraded.` sau 15 giây. Notification queue không có event chờ. Đã khôi phục routing key đúng. | Queue Notification.Api bind với `submission.graded`, nên `submission.grade` không khớp. Do publisher dùng `mandatory: false`, RabbitMQ không báo lỗi và bỏ event không có queue nhận. |
| PT4 | Khi chống trùng bật: cùng EventId chỉ xử lý một lần. Khi bỏ guard: cả hai delivery đều được xử lý. | Guard bật: `EVT-0041-a83e31` được in `Nhan` một lần, lần thứ hai in `Bo qua trung lap`. Guard tạm bỏ: `EVT-0041-7be68b` được in `Nhan` hai lần (lần 1 và `lan 2 TRUNG`). Đã phục hồi guard. | Publisher gửi cùng EventId hai lần. `processedIds` nhận ra ID đã thấy và ACK bản trùng; nếu không có idempotency, nghiệp vụ như thanh toán có thể bị thực hiện hai lần. |

Các kết quả trên được ghi từ log ứng dụng và trạng thái queue RabbitMQ. Ảnh chụp PT1–PT4 chưa được tạo trong lần chạy này; nếu cần nộp minh chứng hình ảnh, hãy chụp màn hình các kết quả trên và lưu vào `anh/` theo tên PT tương ứng.

## 7. Ảnh minh họa hiện có

Ảnh nằm trong thư mục [anh/](./anh/). Tên tệp được giữ theo bộ ảnh hiện có trong repository:

| Phần | Tệp ảnh |
|---|---|
| PubSubDemo – B1 | [pubsubdemo_1_b1.png](./anh/pubsubdemo_1_b1.png) |
| PubSubDemo – B2 | [pubsubdemo_2_b2.png](./anh/pubsubdemo_2_b2.png) |
| PubSubDemo – B3 | [pubsubdemo_3_b3.png](./anh/pubsubdemo_3_b3.png), [pubsubdemo_4_b3.png](./anh/pubsubdemo_4_b3.png), [pubsubdemo_5_b3.png](./anh/pubsubdemo_5_b3.png) |
| PubSubDemo – B4 | [pubsubdemo_6_b4.png](./anh/pubsubdemo_6_b4.png) |
| PubSubDemo – B5 | [pubsubdemo_7_b5.png](./anh/pubsubdemo_7_b5.png), [pubsubdemo_8_b5.png](./anh/pubsubdemo_8_b5.png), [pubsubdemo_9_b5.png](./anh/pubsubdemo_9_b5.png) |
| PubSubDemo – B6 | [pubsubdemo_10_b6.png](./anh/pubsubdemo_10_b6.png), [pubsubdemo_11_b6.png](./anh/pubsubdemo_11_b6.png) |
| PubSubDemo – B7 | [pubsubdemo_12_b7.png](./anh/pubsubdemo_12_b7.png), [pubsubdemo_13_b7.png](./anh/pubsubdemo_13_b7.png) |
| EduSubmit – B1 đến B9 | [Event_1_b1.png](./anh/Event_1_b1.png), [Event_2_b2.png](./anh/Event_2_b2.png), [Event_3_b3.png](./anh/Event_3_b3.png), [Event_4_b4.png](./anh/Event_4_b4.png), [Event_5_b4.png](./anh/Event_5_b4.png), [Event_6_b5.png](./anh/Event_6_b5.png), [Event_7_b6.png](./anh/Event_7_b6.png), [Event_8_b7.png](./anh/Event_8_b7.png), [Event_9_b8.png](./anh/Event_9_b8.png), [Event_10_b8.png](./anh/Event_10_b8.png), [Event_11_b8.png](./anh/Event_11_b8.png), [Event_12_b9.png](./anh/Event_12_b9.png) |

Ảnh PT1–PT4 và phần bài tập chưa có trong thư mục ảnh hiện tại; cần chụp bổ sung nếu yêu cầu nộp minh chứng cho các phần này.

## 8. Lỗi thường gặp

| Hiện tượng | Nguyên nhân / cách xử lý |
|---|---|
| `Couldn't find a project to run` | Terminal đang ở sai thư mục. Dùng `pwd`, rồi chuyển đến thư mục chứa solution hoặc chạy đúng đường dẫn `--project`. |
| `BrokerUnreachableException` | RabbitMQ chưa chạy hoặc không truy cập được cổng `5672`. Khởi động Docker container và thử lại. |
| `address already in use` | Ứng dụng cũ đang giữ cổng `5200` hoặc `5300`; tìm terminal tương ứng và nhấn `Ctrl+C`. |
| `406 PRECONDITION_FAILED` khi khai báo exchange | Cùng tên exchange nhưng loại hoặc thuộc tính khác nhau. Khôi phục cấu hình topic đồng nhất. |
| Build báo tệp đang được sử dụng | Dừng tiến trình .NET đang chạy rồi build lại. |
| Client hết thời gian chờ SignalR | Kiểm tra cả ba dịch vụ, routing key `submission.graded`, hub URL `5300` và event name `SubmissionGraded`. |
| Request 5 trả 404 ngay sau khi gửi bài | Worker cần khoảng hai giây để chấm và Notification.Api cần nhận event; đợi rồi gửi lại GET. |
| Bài tiếp theo không còn là `4101` | `Submission.Api` chưa được khởi động lại hoặc đã nhận thêm request. Mỗi lần khởi động mới, kho RAM reset và ID bắt đầu lại từ `4101`. |

## 9. Ghi chú giới hạn của bản demo

- `SubmissionStore`, `NotificationStore` và kho EventId của PubSubDemo chỉ ở RAM; khởi động lại tiến trình sẽ mất dữ liệu tương ứng.
- Notification queue và exchange được khai báo durable, nhưng container RabbitMQ dùng `--rm`; dừng container sẽ xóa broker cùng dữ liệu.
- Publisher gửi sự kiện với `mandatory: false`; nếu không có queue nào bind, sự kiện không được lưu lại.
- Worker phát event trước khi ACK job. Cách này tránh ACK job rồi mất kết quả, nhưng có thể phát trùng nếu tiến trình dừng giữa lúc publish và ACK; subscriber thực tế cần idempotency bền vững.
- Bài tập mở rộng Analytics.Worker và ghi nhật ký `notifications.jsonl` chưa có trong source hiện tại.
