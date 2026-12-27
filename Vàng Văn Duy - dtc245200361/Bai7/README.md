# Bài 7 - Event-driven và Pub/Sub

**Sinh viên:** Vàng Văn Duy  
**MSSV:** `DTC245200361`  
**Nền tảng:** .NET 10, RabbitMQ.Client 7.2.2

## Cấu trúc

- `PubSubDemo`: topic exchange, publisher/subscriber, routing patterns, idempotency và thử nghiệm phiên bản sự kiện.
- `EventDrivenNotificationSystem`: Submission API, grading worker, notification API/SignalR client và Analytics.Worker (BT1).
- `anh`: nơi lưu ảnh B1-B7 và PT1-PT4. Chưa có ảnh được tạo giả; bổ sung ảnh chụp chạy thực tế sau khi làm các ca.

## Chuẩn bị

Mở PowerShell ở thư mục `Bai7`. Cần .NET 10 và Docker Desktop. MSSV được dùng đúng như yêu cầu trong các `StudentInfo.cs`; mã bài đầu tiên là `36101`, mã sự kiện có tiền tố `EVT-0361-`.

Khởi động RabbitMQ (hostname container viết thường để tương thích quy ước DNS):

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200361 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Mở `http://localhost:15672` (guest / guest). RabbitMQ được chạy foreground; nhấn Ctrl+C để dừng.

## Phần 2 - PubSubDemo

Trong terminal mới:

```powershell
cd PubSubDemo
dotnet build
```

Mở ba terminal riêng để chạy subscribers:

```powershell
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
```

Publisher gửi đủ năm routing key:

```powershell
dotnet run --project src/EventPublisher
```

`order.*` nhận 3 sự kiện, `user.*` nhận 2, `#` nhận 5. Thử chống trùng, thêm trường v2 và routing key ba cấp:

```powershell
dotnet run --project src/EventPublisher -- dup
dotnet run --project src/EventPublisher -- v2
dotnet run --project src/EventPublisher -- order.created.v2
```

Mỗi subscriber có queue exclusive riêng; không chạy đồng thời hai subscriber có cùng binding pattern. Idempotency demo lưu EventId trong RAM nên mất khi tiến trình khởi động lại.

## Phần 3 - EduSubmit 7.3

Trong terminal mới:

```powershell
cd EventDrivenNotificationSystem
dotnet build
```

Chạy từng lệnh trong terminal riêng:

```powershell
dotnet run --project src/Submission.Api
dotnet run --project src/Notification.Api
dotnet run --project src/Grading.Worker
dotnet run --project src/Submission.RealtimeClient
```

`Submission.Api` nghe cổng 5200, `Notification.Api` cổng 5300. Notification consumer ghi các sự kiện chấm thành từng dòng JSON trong `src/Notification.Api/notifications.jsonl`; nếu không ghi được, sự kiện bị nack với `requeue: false`. Có thể đổi đường dẫn nhật ký bằng biến môi trường `Notifications__LogPath`.

Các ca REST 1-9 nằm trong `EventDrivenNotificationSystem/requests.http`. Sau ca 3, đợi khoảng hai giây trước khi gửi ca 5. Mã bài đầu tiên là 36101. Kho trạng thái và notification GET là bộ nhớ tạm, nên được làm mới khi API tương ứng khởi động lại; file JSONL vẫn tồn tại.

### BT1 - Analytics.Worker

Chạy thêm trong terminal riêng:

```powershell
dotnet run --project src/Analytics.Worker
```

Worker bind `submission.*` vào queue bền riêng, đếm submission đã nhận và chấm, đồng thời tránh đếm một routing key/submission ID lặp lại trong cùng tiến trình. API phát `submission.received`; Grading.Worker phát `submission.graded`.

## PT1-PT4 và bằng chứng

Thực hiện từng thử nghiệm theo bảng trong tài liệu PDF; ghi dự đoán, quan sát thực tế và giải thích bằng lời của sinh viên. Không tự điền kết quả/thay ảnh chụp thực tế bằng dữ liệu mẫu.

| Ca | Nội dung | Ảnh cần lưu |
| --- | --- | --- |
| PT1 | So sánh `order.*` và `order.#` với `order.created.v2` | `anh/PT1.png` |
| PT2 | Tắt Notification.Api, gửi hai job rồi bật lại để xem queue bền | `anh/PT2a.png`, `anh/PT2b.png` |
| PT3 | Tạm đổi routing key worker thành `submission.grade`, xác nhận client timeout, rồi khôi phục | `anh/PT3.png` |
| PT4 | So sánh chế độ chống trùng bật/tắt với publisher `dup`, khôi phục code sau thử nghiệm | `anh/PT4a.png`, `anh/PT4b.png` |
| BT1 | Chụp Analytics.Worker thấy cả hai loại sự kiện | `anh/B7.png` |

Để chạy PT3, chỉ sửa tạm routing key trong `Grading.Worker/Program.cs` và hoàn nguyên về `MessagingNames.SubmissionGradedRoutingKey` ngay sau khi chụp. PT4 chỉ comment tạm khối kiểm tra `processedIds.TryAdd`, sau đó bỏ comment và build lại.

## Lưu ý vận hành

- RabbitMQ phải hoạt động trước khi khởi động các dịch vụ tiêu thụ.
- Queue/exchange được khai báo bền, nhưng lệnh Docker mẫu không gắn volume; xóa container sẽ xóa dữ liệu broker.
- Job grading được publish trước sự kiện kết quả, rồi worker mới ack job. Vì vậy có thể có sự kiện lặp trong tình huống worker sập giữa publish và ack; consumer thực tế nên có idempotency bền vững.
- Không commit ảnh thử nghiệm chưa chụp hoặc `notifications.jsonl`.
