# Bài 7 · Event-driven và Pub/Sub với RabbitMQ

Lưu Quang Lực · dtc245200349 · CNTT K23E

## Dự đoán trước khi thử

| Ca | Dự đoán |
|---|---|
| PT1 | order.created.v2 chỉ đến order.# vì phần sau order có hai từ. |
| PT2 | Hai bài vẫn được chấm. Hàng đợi thông báo có Ready = 2 khi dừng dịch vụ, sau đó về 0. |
| PT3 | Worker phát được nhưng không khớp binding. Client hết 15 giây mà không nhận kết quả. |
| PT4 | Có kiểm tra EventId thì xử lý một lần, bỏ kiểm tra thì xử lý hai lần. |

## Chạy trên máy cá nhân

Dùng .NET 10, Docker Desktop ở chế độ Linux containers, PowerShell 7, Windows Terminal và REST Client của VS Code. Mở PowerShell tại thư mục Bai7. Nếu cổng 5672 hoặc 15672 đã có ứng dụng dùng, kiểm tra bằng `docker ps` trước khi khởi động. Chỉ tạo container một lần.

```powershell
git rev-parse --short HEAD
docker run -d --name edusubmit-rabbitmq --hostname rmq-dtc245200349 -p 127.0.0.1:5672:5672 -p 127.0.0.1:15672:15672 rabbitmq:3-management
docker exec edusubmit-rabbitmq rabbitmq-diagnostics -q ping
```

Những lần sau dùng `docker start edusubmit-rabbitmq` nếu container đã dừng. Chờ lệnh ping báo thành công. Mở [RabbitMQ Management](http://localhost:15672) trên máy cục bộ với tài khoản mặc định guest/guest.

### PubSubDemo

Chạy `pwsh -File .\Chay.ps1 B2`. Ba subscriber đăng ký trước, publisher phát sau 8 giây. Trên máy chậm, nếu chưa đủ ba binding thì chạy lại lệnh phát sau khi cả ba cửa sổ đã sẵn sàng. Có thể chạy từng lệnh dưới đây ở các terminal riêng tại PubSubDemo.

```powershell
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
dotnet run --project src/EventPublisher -- all
```

Thay `all` bằng `dup`, `v2` hoặc `order.created.v2` để thử các trường hợp khác. Chế độ v2 vẫn phát khóa order.created nhưng bổ sung Priority vào JSON. Subscriber đọc được phiên bản 2.0 vì bỏ qua trường lạ. Dừng các subscriber bằng Ctrl+C trước khi mở lại cùng mẫu vì queue là exclusive.

### EduSubmit

Chạy `pwsh -File .\Chay.ps1 B4` để mở hai API, worker và client. Muốn chạy cả thống kê, mở Analytics.Worker trước khi nộp bài. Có thể chạy thủ công theo thứ tự dưới đây, mỗi lệnh ở một terminal trong EventDrivenNotificationSystem.

```powershell
dotnet run --project src/Submission.Api
dotnet run --project src/Notification.Api
dotnet run --project src/Grading.Worker
dotnet run --project src/Analytics.Worker
dotnet run --project src/Submission.RealtimeClient
```

Chờ các dịch vụ báo đang nghe trước khi chạy client. Dừng từng chương trình bằng Ctrl+C trước khi build lại để tránh khóa DLL. Chạy `docker stop edusubmit-rabbitmq` khi dùng xong.

## Kết quả kiểm thử

B2 và B4 ghi lại lần chạy ở commit `5572c902`. B6 ghi lại phản hồi của REST Client trong VS Code. Các ảnh B1, B3, B5, B7 và PT1–PT4 ghi lại lần kiểm tra ở `bac36f01`. PT3 và PT4b dùng bản sao sửa tạm để giữ nguyên mã nguồn bài nộp. Khi API khởi động lại, mã bài có thể lặp vì bộ đếm nằm trong RAM.

| Ca | Thao tác | Kết quả quan sát | Ảnh |
|---|---|---|---|
| B1 | Kiểm tra container và Overview | Node rabbit@rmq-dtc245200349 | ![B1](anh/B1.png) |
| B2 | Phát 5 sự kiện khi cả ba subscriber đã đăng ký | order.* nhận 3, user.* nhận 2, # nhận 5. EventId bắt đầu bằng EVT-0349- | ![B2](anh/B2.png) |
| B3 | Mở Bindings của demo.events | Ba queue riêng ứng với ba mẫu | ![B3](anh/B3.png) |
| B4 | Client nộp bài và gọi WatchSubmission | Nhóm submission:34901 nhận SignalR, điểm 8 | ![B4](anh/B4.png) |
| B5 | Kiểm tra Connections | Grading.Worker và Notification.Api mang MSSV | ![B5](anh/B5.png) |
| B6 | Gửi ca 5 từ REST Client | HTTP 200, bài 34901 Graded, điểm 8 | ![B6](anh/B6.jpg) |
| B7 | Bật Analytics.Worker trước khi POST | Nhận submission.received rồi submission.graded cho bài 34901, đếm 1 bài nhận và 1 bài chấm | ![B7](anh/B7.png) |

### Tám ca HTTP

Mở [requests.http](EventDrivenNotificationSystem/requests.http). Sau ca 3, lấy submissionId vừa trả về làm @id. Đợi worker chấm khoảng 2 giây trước ca 5. Nếu chạy B4 trước thì mã mới sẽ khác 34901.

| Ca | Yêu cầu | Kết quả thật |
|---|---|---|
| 1 | GET / trên cổng 5200 | 200, Submission.Api đang chạy |
| 2 | GET / trên cổng 5300 | 200, student là dtc245200349 |
| 3 | POST bài hợp lệ | 202, mã 34901, Processing |
| 4 | GET trạng thái tại Submission.Api | 200, Processing |
| 5 | GET thông báo tại Notification.Api | 200, Graded, score 8 |
| 6 | GET thông báo mã 99999 | 404 |
| 7 | GET bài mã 99999 | 404 |
| 8 | POST JSON thiếu giá trị studentId và dấu đóng | 400 |

![Kết quả chạy tám ca](anh/HTTP.png)

## Bảng phá thử

| Ca | Thao tác | Dự đoán | Kết quả thật và giải thích | Ảnh |
|---|---|---|---|---|
| PT1 | Bật order.* và order.# rồi phát order.created.v2 | Chỉ order.# nhận | Chỉ order.# in Nhan cho EVT-0349-5f107a. Khóa có ba từ. Dấu * thay đúng một từ, còn # thay được cả created.v2. | ![PT1](anh/PT1.png) |
| PT2 | Sau khi queue đã bind, dừng Notification.Api, POST hai lần rồi bật lại | Hai sự kiện chờ trong queue | Worker chấm 34902 và 34903. Ready/Consumers từ 2/0 về 0/1. Queue bền vẫn nhận khi dịch vụ tắt. Nếu chưa có binding phù hợp lúc phát thì exchange không lưu tin để phát bù. | ![PT2a](anh/PT2a.png) ![PT2b](anh/PT2b.png) |
| PT3 | Thay khóa trong worker bằng submission.grade rồi chạy client | Client hết thời gian chờ | Worker chấm bài 34904 được 8 điểm và publish không báo lỗi. Khóa thiếu d không khớp binding. Với mandatory=false, tin không định tuyến được bị bỏ, client hết 15 giây. | ![PT3](anh/PT3.png) |
| PT4 | Phát dup trước và sau khi comment khối TryAdd | Một lần so với hai lần | PT4a xử lý `EVT-0349-94ef95` một lần, bỏ qua và ACK bản trùng. PT4b xử lý `EVT-0349-590ae1` hai lần. Nếu mỗi lần xử lý đều ghi một giao dịch, một khoản thanh toán sẽ bị ghi hai lần. | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |

## Giải thích

1. **Vì sao trả 202?** Khi POST thành công, API đã chuyển job sang RabbitMQ nhưng worker còn phải chấm. 202 Accepted cho biết yêu cầu đã được tiếp nhận để xử lý sau. Client dùng mã bài và statusUrl để tra cứu. Trả 200 kèm kết quả chấm ở thời điểm đó sẽ gây hiểu nhầm vì chưa có điểm.
2. **Vì sao một job nhưng nhiều bên nhận kết quả?** Các worker cạnh tranh trên cùng queue edusubmit.grading.jobs. Mỗi lần giao chỉ đến một worker. Khi chấm xong, worker phát sự kiện lên topic exchange edusubmit.submission.events. Notification và Analytics có queue riêng nên cùng nhận một bản. Worker dùng prefetch 1 và ACK sau khi phát. Nếu mất kết nối trước ACK, job có thể được giao lại. Bộ nhớ EventId trong demo chỉ chống trùng trong một phiên, hệ thống thật cần lưu khóa bền và xử lý trong giao dịch.
3. **Vì sao ca 4 và ca 5 khác nhau?** Submission.Api chỉ lưu Processing. Notification.Api nhận sự kiện, ghi nhật ký, lưu điểm rồi đẩy tới nhóm SignalR theo mã bài trước khi ACK. Người vào nhóm muộn có thể đọc lại kết quả qua REST khi dịch vụ chưa khởi động lại. Muốn đổi trạng thái ở Submission.Api, thêm queue riêng bind submission.graded và cập nhật theo SubmissionId, tránh ghi trùng khi giao lại.

**BT3.** Notification.Api ghi mỗi sự kiện vào một dòng trong notifications.jsonl tại thư mục chạy. Nếu không có quyền ghi hoặc ổ đĩa đầy, requeue=true có thể khiến cùng tin lỗi quay lại ngay và chiếm tài nguyên. Bản này NACK với requeue=false, chưa cấu hình dead-letter exchange nên tin lỗi có thể mất. Tệp nhật ký không được đưa lên Git.

Đã kiểm tra tệp nhật ký sau PT2. Hai dòng ứng với bài 34902 và 34903 đều có trạng thái Graded và điểm 8. Ca mất quyền ghi chưa được thử.
