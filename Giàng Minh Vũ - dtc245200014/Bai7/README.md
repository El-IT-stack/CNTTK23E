# BÀI 7 – EVENT-DRIVEN VÀ PUBLISH/SUBSCRIBE VỚI RABBITMQ

## 1. Thông tin sinh viên

- **Họ và tên:** Giàng Minh Vũ
- **Mã sinh viên:** dtc245200014
- **Lớp:** PTUDPTK23 / CNTTK23E
- **Môn học:** Phát triển ứng dụng phân tán
- **Bài thực hành:** Bài 7 – Event-driven và Pub/Sub với RabbitMQ

## 2. Mục tiêu bài thực hành

Bài thực hành giúp tìm hiểu và triển khai mô hình giao tiếp bất đồng bộ giữa các thành phần trong hệ thống phân tán thông qua RabbitMQ.

Các nội dung đã thực hiện:

- Tìm hiểu mô hình Publish/Subscribe.
- Sử dụng Topic Exchange và Routing Key.
- Xây dựng Publisher và nhiều Subscriber.
- Tìm hiểu cách tạo Queue và Binding.
- Xây dựng hệ thống EduSubmit nhận bài, chấm bài và gửi thông báo.
- Sử dụng RabbitMQ để truyền sự kiện giữa các dịch vụ.
- Sử dụng SignalR để gửi kết quả chấm bài đến máy khách.
- Kiểm thử các tình huống bình thường và các tình huống phá thử PT1–PT4.
- Tìm hiểu cơ chế xử lý trùng sự kiện (Idempotency).

## 3. Môi trường thực hiện

| Thành phần               | Công nghệ          |
| ------------------------ | ------------------ |
| Hệ điều hành             | Windows            |
| IDE                      | Visual Studio Code |
| Ngôn ngữ                 | C#                 |
| Nền tảng                 | .NET               |
| Message Broker           | RabbitMQ 3.13.7    |
| Container                | Docker             |
| Giao thức truyền tin     | AMQP               |
| Giao tiếp thời gian thực | SignalR            |
| Kiểm thử API             | REST Client        |

### 3.1. Thông tin RabbitMQ

- RabbitMQ Management: `http://localhost:15672`
- Username: `guest`
- Password: `guest`
- Hostname: `rmq-dtc245200014`

RabbitMQ được chạy bằng Docker với hostname mang mã sinh viên để phân biệt môi trường thực hành.

### 3.2. Cấu trúc thư mục

```text
Bai7/
├── PubSubDemo/
│   └── src/
│       ├── EventPublisher/
│       └── EventSubscriber/
│
├── EventDrivenNotificationSystem/
│   ├── src/
│   │   ├── EduSubmit.Contracts/
│   │   ├── Submission.Api/
│   │   ├── Grading.Worker/
│   │   ├── Notification.Api/
│   │   └── Submission.RealtimeClient/
│   └── requests.http
│
├── anh/
│   ├── B1.png
│   ├── B2.png
│   ├── B3.png
│   ├── B4.png
│   ├── B5.png
│   ├── B6.png
│   ├── PT1.png
│   ├── PT2a.png
│   ├── PT2b.png
│   ├── PT3.png
│   ├── PT4a.png
│   └── PT4b.png
│
└── README.md
```

## 4. Phần 1 – Chuẩn bị RabbitMQ

### 4.1. Khởi chạy RabbitMQ

Sử dụng Docker để khởi chạy RabbitMQ:

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200014 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Sau khi khởi chạy thành công, truy cập trang quản trị RabbitMQ tại:

`http://localhost:15672`

Đăng nhập bằng tài khoản `guest/guest`.

### 4.2. Kiểm tra hostname

Truy cập trang Overview của RabbitMQ và kiểm tra hostname của node.

**Kết quả:** RabbitMQ hoạt động với hostname `rabbit@rmq-dtc245200014`.

Ảnh minh chứng:

![B1 - RabbitMQ Overview](anh/B1.png)

## 5. Phần 2 – PubSubDemo

### 5.1. Mục tiêu

Xây dựng một ứng dụng minh họa mô hình Publish/Subscribe:

- EventPublisher: phát các sự kiện lên Exchange.
- EventSubscriber: nhận sự kiện theo Routing Key.
- RabbitMQ: trung gian tiếp nhận và định tuyến sự kiện.

Các Subscriber sử dụng những mẫu Routing Key khác nhau:

| Subscriber   | Binding Pattern | Ý nghĩa                                 |
| ------------ | --------------- | --------------------------------------- |
| Subscriber 1 | `order.*`       | Nhận sự kiện có đúng một từ sau `order` |
| Subscriber 2 | `user.*`        | Nhận sự kiện thuộc nhóm user            |
| Subscriber 3 | `#`             | Nhận tất cả sự kiện                     |

### 5.2. Chạy các chương trình

Chạy các Subscriber:

```powershell
dotnet run --project src/EventSubscriber -- "order.*"
```

```powershell
dotnet run --project src/EventSubscriber -- "user.*"
```

```powershell
dotnet run --project src/EventSubscriber -- "#"
```

Chạy Publisher:

```powershell
dotnet run --project src/EventPublisher
```

### 5.3. Kết quả kiểm thử

Các Subscriber được khởi chạy và kết nối đến RabbitMQ. Publisher phát sự kiện, RabbitMQ định tuyến sự kiện đến những hàng đợi có Binding phù hợp.

**Kết quả:** Các Subscriber nhận được sự kiện theo đúng mẫu đăng ký. Subscriber `#` có thể nhận các sự kiện thuộc nhiều nhóm Routing Key.

Ảnh minh chứng:

![B2 - Publisher và các Subscriber](anh/B2.png)

### 5.4. Kiểm tra Exchange và Binding

Truy cập RabbitMQ Management → Exchanges để kiểm tra Exchange `demo.events` và các Binding.

**Kết quả:** Exchange hoạt động theo kiểu Topic. Các hàng đợi Subscriber được liên kết với Exchange thông qua những Binding Pattern tương ứng.

Ảnh minh chứng:

![B3 - RabbitMQ Exchanges và Bindings](anh/B3.png)

## 6. Phần 3 – EduSubmit 7.3

### 6.1. Mục tiêu

Xây dựng hệ thống nhận bài nộp, xử lý chấm điểm và gửi thông báo kết quả theo mô hình Event-driven.

Hệ thống gồm các thành phần:

| Thành phần                | Nhiệm vụ                                   |
| ------------------------- | ------------------------------------------ |
| Submission.Api            | Nhận bài nộp và đưa công việc vào hàng đợi |
| Grading.Worker            | Nhận công việc, chấm điểm và phát sự kiện  |
| Notification.Api          | Nhận sự kiện chấm xong và gửi thông báo    |
| Submission.RealtimeClient | Kết nối SignalR và nhận kết quả            |
| EduSubmit.Contracts       | Chứa các hợp đồng, thông điệp dùng chung   |
| RabbitMQ                  | Trung gian truyền tải công việc và sự kiện |

### 6.2. Luồng xử lý

1. Sinh viên gửi bài nộp đến Submission.Api.
2. Submission.Api tạo mã bài nộp và đưa công việc vào hàng đợi RabbitMQ.
3. API trả về trạng thái `202 Accepted`, bài nộp đang ở trạng thái `Processing`.
4. Grading.Worker nhận công việc từ hàng đợi.
5. Worker thực hiện chấm điểm.
6. Sau khi chấm xong, Worker phát sự kiện `submission.graded` lên Topic Exchange.
7. Notification.Api nhận sự kiện thông qua hàng đợi riêng.
8. Notification.Api gửi kết quả đến máy khách thông qua SignalR.
9. Submission.RealtimeClient nhận thông báo và hiển thị kết quả.

### 6.3. Chạy các dịch vụ

Mở các terminal riêng và chạy lần lượt:

**Terminal 1 – Submission.Api**

```powershell
dotnet run --project src/Submission.Api
```

**Terminal 2 – Notification.Api**

```powershell
dotnet run --project src/Notification.Api
```

**Terminal 3 – Grading.Worker**

```powershell
dotnet run --project src/Grading.Worker
```

**Terminal 4 – Submission.RealtimeClient**

```powershell
dotnet run --project src/Submission.RealtimeClient
```

### 6.4. Kết quả thực hiện

Các dịch vụ khởi chạy và kết nối với RabbitMQ. Grading.Worker nhận công việc, thực hiện chấm bài và phát sự kiện `submission.graded`.

Notification.Api nhận sự kiện và chuyển kết quả đến máy khách thông qua SignalR.

**Kết quả:** Máy khách kết nối SignalR thành công và nhận được thông báo bài nộp đã chấm xong.

Ảnh minh chứng:

![B4 - Các dịch vụ EduSubmit hoạt động](anh/B4.png)

### 6.5. Kiểm tra Connections trên RabbitMQ

Truy cập RabbitMQ Management → Connections để kiểm tra các kết nối của dịch vụ.

**Kết quả:** RabbitMQ hiển thị các kết nối của hệ thống, trong đó có:

- `Grading.Worker-dtc245200014`
- `Notification.Api-dtc245200014`

Các kết nối sử dụng node RabbitMQ có hostname `rmq-dtc245200014`.

Ảnh minh chứng:

![B5 - RabbitMQ Connections](anh/B5.png)

## 7. Kiểm thử API bằng requests.http

Sử dụng REST Client trong Visual Studio Code để thực hiện các ca kiểm thử được cung cấp trong tệp `requests.http`.

### 7.1. Danh sách các ca kiểm thử

| Ca  | Nội dung                         | Kết quả mong đợi         |
| --- | -------------------------------- | ------------------------ |
| 1   | Kiểm tra Submission.Api          | 200 OK                   |
| 2   | Kiểm tra Notification.Api        | 200 OK, có MSSV          |
| 3   | Gửi bài nộp                      | 202 Accepted, Processing |
| 4   | Kiểm tra trạng thái bài nộp      | 200 OK, Processing       |
| 5   | Kiểm tra kết quả chấm bài        | 200 OK, Graded và Score  |
| 6   | Truy vấn thông báo không tồn tại | 404 Not Found            |
| 7   | Truy vấn bài nộp không tồn tại   | 404 Not Found            |
| 8   | Gửi dữ liệu JSON không hợp lệ    | 400 Bad Request          |

### 7.2. Kết quả thực tế

Các ca kiểm thử được thực hiện thông qua `requests.http`.

- Các API hoạt động và trả về phản hồi theo đúng chức năng.
- Khi gửi bài, API trả về `202 Accepted`.
- Bài nộp được xử lý ở trạng thái `Processing`.
- Sau khi Worker chấm xong, Notification.Api nhận sự kiện và trả về kết quả `Graded`.
- Các trường hợp không tìm thấy dữ liệu trả về `404 Not Found`.
- Dữ liệu JSON không hợp lệ trả về `400 Bad Request`.

Mã bài nộp đầu tiên theo MSSV là `1401`. Kết quả kiểm thử hiển thị bài nộp `1401`, sinh viên `dtc245200014`, điểm `8` và trạng thái `Graded`.

Ảnh minh chứng:

![B6 - requests.http và kết quả Graded](anh/B6.png)

## 8. Phần 4 – Phá thử PT1–PT4

Các ca phá thử được thực hiện để kiểm tra cách RabbitMQ định tuyến sự kiện, khả năng lưu tin nhắn khi dịch vụ nhận bị tắt, ảnh hưởng của Routing Key sai và cơ chế chống xử lý trùng.

### 8.1. PT1 – Kiểm tra wildcard Routing Key

**Mục tiêu:**

Kiểm tra sự khác nhau giữa hai Binding Pattern `order.*` và `order.#`.

**Dự đoán trước khi chạy:**

- Subscriber `order.*` chỉ nhận Routing Key có đúng một từ sau `order`.
- Subscriber `order.#` nhận Routing Key có từ không hoặc nhiều từ sau `order`.
- Sự kiện `order.created.v2` sẽ được nhận bởi `order.#`, không được nhận bởi `order.*`.

**Thao tác:**

Chạy Subscriber `order.*`:

```powershell
dotnet run --project src/EventSubscriber -- "order.*"
```

Chạy Subscriber `order.#`:

```powershell
dotnet run --project src/EventSubscriber -- "order.#"
```

Chạy Publisher:

```powershell
dotnet run --project src/EventPublisher -- order.created.v2
```

**Kết quả thực tế:**

- Publisher phát sự kiện với Routing Key `order.created.v2`.
- Subscriber `order.*` không nhận sự kiện.
- Subscriber `order.#` nhận được sự kiện `order.created.v2`.

**Giải thích:**

Trong Topic Exchange, dấu `*` đại diện cho đúng một từ, còn dấu `#` đại diện cho không hoặc nhiều từ. Routing Key `order.created.v2` có hai từ sau `order`, vì vậy không khớp với `order.*` nhưng khớp với `order.#`.

**Kết luận:** PT1 đạt yêu cầu.

Ảnh minh chứng:

![PT1 - Kiểm tra wildcard Routing Key](anh/PT1.png)

### 8.2. PT2a – Tắt Notification.Api và kiểm tra hàng đợi

**Mục tiêu:**

Kiểm tra khả năng lưu trữ tin nhắn của hàng đợi khi dịch vụ nhận thông báo không hoạt động.

**Dự đoán trước khi chạy:**

Khi Notification.Api bị tắt, Grading.Worker vẫn có thể chấm bài và phát sự kiện. Nếu hàng đợi được khai báo bền vững và tin nhắn được publish dạng persistent, các sự kiện sẽ được lưu trong RabbitMQ để chờ dịch vụ nhận hoạt động trở lại.

**Thao tác:**

1. Dừng Notification.Api bằng `Ctrl + C`.
2. Giữ Submission.Api và Grading.Worker hoạt động.
3. Gửi ca kiểm thử nộp bài hai lần.
4. Truy cập RabbitMQ Management → Queues.
5. Mở hàng đợi `edusubmit.notifications.submission-graded`.
6. Kiểm tra hai cột Ready và Consumers.

**Kết quả thực tế:**

RabbitMQ hiển thị:

- Queue: `edusubmit.notifications.submission-graded`.
- Ready: `2`.
- Consumers: `0`.
- Hàng đợi ở trạng thái hoạt động nhưng không có Consumer nhận tin.

**Giải thích:**

Khi Notification.Api dừng, không còn Consumer đăng ký nhận sự kiện. RabbitMQ vẫn lưu các tin nhắn trong hàng đợi bền vững thay vì xóa chúng ngay lập tức.

**Kết luận:** PT2a đạt yêu cầu.

Ảnh minh chứng:

![PT2a - Hàng đợi có 2 tin nhắn chờ](anh/PT2a.png)

### 8.3. PT2b – Khởi động lại Notification.Api

**Mục tiêu:**

Kiểm tra khả năng nhận lại các tin nhắn đang chờ sau khi dịch vụ Notification.Api được khởi động lại.

**Dự đoán trước khi chạy:**

Khi Notification.Api hoạt động trở lại, Consumer sẽ kết nối với RabbitMQ và nhận các tin nhắn còn tồn tại trong hàng đợi. Số lượng Ready sẽ giảm về 0 sau khi xử lý thành công.

**Thao tác:**

1. Khởi động lại Notification.Api:

```powershell
dotnet run --project src/Notification.Api
```

2. Mở RabbitMQ Management và kiểm tra Queue.
3. Theo dõi log của Notification.Api.
4. Kiểm tra số lượng tin nhắn Ready và Consumers.

**Kết quả thực tế:**

- Notification.Api kết nối lại RabbitMQ.
- Consumer nhận các sự kiện `submission.graded` đang chờ.
- Các thông báo được xử lý và gửi đến máy khách.
- Số lượng Ready giảm về `0`.
- Consumers tăng lên `1` khi Notification.Api đang hoạt động.

**Giải thích:**

RabbitMQ giữ lại tin nhắn trong hàng đợi khi Consumer tạm thời không hoạt động. Khi Consumer kết nối trở lại, các tin nhắn được chuyển đến để xử lý. Sau khi xử lý và ACK thành công, RabbitMQ xóa tin nhắn khỏi hàng đợi.

**Kết luận:** PT2b đạt yêu cầu.

Ảnh minh chứng:

![PT2b - Notification.Api nhận lại tin nhắn](anh/PT2b.png)

### 8.4. PT3 – Cố tình sửa sai Routing Key

**Mục tiêu:**

Kiểm tra hậu quả khi Publisher phát sự kiện với Routing Key không khớp với Binding của hàng đợi Notification.Api.

**Dự đoán trước khi chạy:**

Nếu sửa Routing Key từ `submission.graded` thành `submission.grade`, sự kiện sẽ không khớp với Binding `submission.graded` của Notification.Api.

Worker vẫn có thể chấm bài và phát sự kiện thành công, nhưng máy khách sẽ không nhận được thông báo chấm bài qua SignalR và phải chờ đến khi hết thời gian chờ.

**Thao tác:**

Mở tệp:

`src/Grading.Worker/Program.cs`

Tìm đoạn khai báo Routing Key trong phương thức `PublishGradedEventAsync`:

```csharp
await channel.BasicPublishAsync(
    exchange: MessagingNames.SubmissionEventsExchange,
    routingKey: "submission.grade",
    mandatory: false,
    basicProperties: properties,
    body: body);
```

Ở đây đã cố tình sửa thành `submission.grade`, thiếu chữ `d` ở cuối so với Routing Key đúng là `submission.graded`.

Sau đó:

1. Dừng Grading.Worker bằng `Ctrl + C`.
2. Chạy lại Grading.Worker.
3. Chạy Submission.RealtimeClient.
4. Theo dõi kết quả ở terminal của Worker và máy khách.

**Kết quả thực tế:**

- Grading.Worker vẫn nhận công việc và chấm bài.
- Worker vẫn in thông báo đã chấm bài và phát sự kiện `submission.graded` theo nội dung log.
- Máy khách kết nối SignalR nhưng không nhận được thông báo kết quả chấm bài.
- Sau khoảng 15 giây, máy khách hiển thị thông báo hết thời gian chờ.

**Giải thích:**

Topic Exchange định tuyến dựa trên sự khớp giữa Routing Key và Binding Pattern. Khi Routing Key bị viết sai, RabbitMQ không chuyển sự kiện đến hàng đợi mà Notification.Api đang theo dõi. Vì vậy, Worker vẫn hoàn thành việc chấm bài nhưng máy khách không nhận được thông báo.

**Kết luận:** PT3 đạt yêu cầu. Thử nghiệm cho thấy Routing Key phải khớp chính xác với Binding để sự kiện được định tuyến đến đúng hàng đợi.

**Lưu ý:** Sau khi chụp ảnh, đã khôi phục Routing Key về giá trị đúng:

```csharp
routingKey: MessagingNames.SubmissionGradedRoutingKey,
```

Ảnh minh chứng:

![PT3 - Sai Routing Key và máy khách hết thời gian chờ](anh/PT3.png)

### 8.5. PT4a – Kiểm tra cơ chế chống xử lý trùng

**Mục tiêu:**

Kiểm tra cơ chế Idempotency khi Subscriber nhận nhiều tin nhắn có cùng EventId.

**Dự đoán trước khi chạy:**

Khi cơ chế chống trùng được bật, nếu Subscriber nhận hai tin nhắn có cùng EventId thì chỉ xử lý tin nhắn đầu tiên. Tin nhắn trùng lặp sẽ bị bỏ qua và ACK để RabbitMQ không gửi lại.

**Thao tác:**

Giữ nguyên đoạn code chống trùng trong `EventSubscriber/Program.cs`:

```csharp
if (!processedIds.TryAdd(evt.EventId, 0))
{
    Console.WriteLine(
        $"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Bo qua trung lap: {evt.EventId}");

    await channel.BasicAckAsync(
        eventArgs.DeliveryTag,
        multiple: false);

    return;
}
```

Chạy Subscriber:

```powershell
dotnet run --project src/EventSubscriber -- "#"
```

Chạy Publisher:

```powershell
dotnet run --project src/EventPublisher -- dup
```

**Kết quả thực tế:**

- Publisher phát hai tin nhắn có cùng EventId.
- Subscriber nhận tin nhắn đầu tiên và xử lý bình thường.
- Khi nhận tin nhắn thứ hai có cùng EventId, Subscriber in thông báo `Bo qua trung lap`.
- EventId trùng chỉ được xử lý một lần.

**Giải thích:**

`processedIds.TryAdd()` kiểm tra EventId đã tồn tại trong tập hợp hay chưa. Nếu EventId đã tồn tại, phương thức trả về `false`, chương trình bỏ qua việc xử lý nội dung sự kiện và ACK tin nhắn.

**Kết luận:** PT4a đạt yêu cầu. Cơ chế Idempotency giúp hạn chế xử lý một sự kiện nhiều lần.

Ảnh minh chứng:

![PT4a - Bật cơ chế chống xử lý trùng](anh/PT4a.png)

### 8.6. PT4b – Tắt cơ chế chống xử lý trùng

**Mục tiêu:**

Kiểm tra sự khác biệt khi loại bỏ cơ chế chống xử lý trùng EventId.

**Dự đoán trước khi chạy:**

Nếu comment toàn bộ khối `if (!processedIds.TryAdd(...))`, Subscriber sẽ không còn kiểm tra EventId đã được xử lý hay chưa. Vì vậy, hai tin nhắn trùng lặp đều được xử lý.

**Thao tác:**

Trong `EventSubscriber/Program.cs`, comment toàn bộ khối chống trùng:

```csharp
// if (!processedIds.TryAdd(evt.EventId, 0))
// {
//     Console.WriteLine(
//         $"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Bo qua trung lap: {evt.EventId}");
//     await channel.BasicAckAsync(
//         eventArgs.DeliveryTag,
//         multiple: false);
//     return;
// }
```

Sau đó:

1. Khởi động lại Subscriber.
2. Chạy Publisher với chế độ phát trùng:

```powershell
dotnet run --project src/EventPublisher -- dup
```

3. Quan sát log của Subscriber.

**Kết quả thực tế:**

- Publisher phát hai tin nhắn có cùng EventId.
- Subscriber nhận và xử lý tin nhắn lần thứ nhất.
- Subscriber tiếp tục nhận và xử lý tin nhắn lần thứ hai.
- Cùng một EventId được xử lý hai lần.
- Log hiển thị nội dung sự kiện với lần xử lý thứ nhất và lần xử lý thứ hai.

**Giải thích:**

Khi bỏ qua đoạn kiểm tra `processedIds.TryAdd()`, chương trình không còn phát hiện sự kiện đã được xử lý trước đó. Do đó, mỗi lần nhận được tin nhắn, Subscriber đều thực hiện xử lý.

Trong hệ thống thực tế, việc xử lý trùng có thể gây ra hậu quả như thanh toán hai lần, trừ tiền nhiều lần hoặc tạo dữ liệu bị trùng lặp.

**Kết luận:** PT4b đạt yêu cầu. Cơ chế Idempotency rất quan trọng để hạn chế các tác động không mong muốn khi hệ thống nhận lại cùng một sự kiện.

**Lưu ý:** Sau khi hoàn thành PT4b, đã khôi phục lại đoạn code chống trùng bằng cách bỏ comment để hệ thống trở về trạng thái ban đầu.

Ảnh minh chứng:

![PT4b - Tắt cơ chế chống xử lý trùng](anh/PT4b.png)

## 9. Bảng tổng hợp kết quả kiểm thử

| Mã kiểm thử | Nội dung                                        | Kết quả |
| ----------- | ----------------------------------------------- | ------- |
| B1          | Khởi chạy RabbitMQ mang MSSV                    | Đạt     |
| B2          | Publisher và các Subscriber hoạt động           | Đạt     |
| B3          | Kiểm tra Exchange và Binding                    | Đạt     |
| B4          | Các dịch vụ EduSubmit và SignalR                | Đạt     |
| B5          | Kiểm tra Connections trên RabbitMQ              | Đạt     |
| B6          | Kiểm thử 8 ca bằng requests.http                | Đạt     |
| PT1         | Kiểm tra wildcard `*` và `#`                    | Đạt     |
| PT2a        | Tắt Notification.Api, kiểm tra tin nhắn chờ     | Đạt     |
| PT2b        | Khởi động lại Notification.Api và nhận tin nhắn | Đạt     |
| PT3         | Cố tình sửa sai Routing Key                     | Đạt     |
| PT4a        | Bật cơ chế chống xử lý trùng                    | Đạt     |
| PT4b        | Tắt cơ chế chống xử lý trùng                    | Đạt     |

## 10. Kết luận

Sau khi hoàn thành Bài 7, em đã xây dựng và kiểm thử được hai ví dụ ứng dụng phân tán sử dụng RabbitMQ.

Đối với PubSubDemo, em hiểu được cách Publisher phát sự kiện lên Topic Exchange và cách nhiều Subscriber nhận sự kiện dựa trên Binding Pattern.

Đối với EduSubmit 7.3, em đã triển khai được luồng xử lý bài nộp bất đồng bộ: API nhận bài, Worker chấm điểm, phát sự kiện `submission.graded`, Notification.Api nhận sự kiện và gửi kết quả đến máy khách qua SignalR.

Thông qua các ca phá thử PT1–PT4, em hiểu rõ hơn về:

- Sự khác nhau giữa wildcard `*` và `#`.
- Cách hàng đợi bền vững lưu tin nhắn khi Consumer tạm dừng.
- Ảnh hưởng của việc khai báo sai Routing Key.
- Vai trò của cơ chế Idempotency trong việc ngăn chặn xử lý sự kiện trùng lặp.

**Kết quả:** Đã hoàn thành các nội dung chính của Bài 7 theo tài liệu hướng dẫn, bao gồm PubSubDemo, EduSubmit 7.3, kiểm thử API và các ca phá thử PT1–PT4.

---

**Ghi chú:** Các ảnh minh chứng được lưu trong thư mục `anh/` và được liên kết trực tiếp trong README này.
