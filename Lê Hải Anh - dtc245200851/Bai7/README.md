# Bài 7 — Event-driven và Pub/Sub với RabbitMQ

**Lê Hải Anh — dtc245200851**

Thực hiện theo `Bai7_Hướng_dẫn_SV.pdf`: PubSubDemo (P1–P7), EduSubmit (E1–E9), PT1–PT4, BT1 Analytics và BT3 JSONL. Nhánh nộp bài là `dtc245200851/CNTTK23E:nop-bai7`, gửi Pull Request vào `PTUDPTK23/CNTTK23E:main`.

## 1. Cấu trúc và môi trường

```text
Bai7/
├── PubSubDemo/                         # EventContracts, EventPublisher, EventSubscriber
├── EventDrivenNotificationSystem/      # EduSubmit.Contracts, Submission.Api,
│   ├── requests.http                  # 11 ca: 8 bắt buộc + 3 bổ sung
│   └── src/                           # Grading.Worker, Notification.Api,
│                                      # Submission.RealtimeClient, Analytics.Worker
├── scripts/                           # Build, bật broker, chạy từng project, PT3
├── kiem-thu/                          # Bộ chạy kiểm thử, kết quả HTTP/JSON
├── anh/                               # Ảnh màn hình chạy thật
└── compose.yaml
```

- .NET SDK 10; RabbitMQ.Client 7.2.2; SignalR.Client 10.0.16 (đã vá cảnh báo của bản 10.0.0).
- Tổng cộng **2 solution, 9 project**. EduSubmit gồm 5 project chính và Analytics.Worker bổ sung.
- API nhận bài: `http://localhost:5200`; Notification/SignalR: `http://localhost:5300`.
- RabbitMQ riêng: `localhost:5674`; Management: **http://localhost:15674**, `guest/guest`.
- Broker tên `bai7-rabbitmq-dtc245200851`, hostname `rabbit@rmq-dtc245200851`.

**Khác biệt cổng so với PDF:** máy đang có hệ thống khác dùng 5672/15672. Compose ánh xạ 5674→5672 và 15674→15672 để giữ nguyên hệ thống đó. Các chương trình đã thống nhất cổng 5674. Có thể đổi qua `RabbitMq__HostName`, `RabbitMq__Port`; PubSub dùng `RabbitMQ__HostName`, `RabbitMQ__Port`. Hai web API còn đọc `RabbitMq` trong appsettings.json. Không sửa các tên exchange, queue và routing key trong hợp đồng.

`Last4 = 0851`; mã bài đầu = `851 × 100 + 1 = 85101`; EventId theo `EVT-0851-xxxxxx`. Mã bài và kho kết quả ở RAM nên chạy lại API sẽ bắt đầu lại dãy số. Không dùng cách cấp ID này cho hệ thống thật.

## 2. Build và chạy

Mở PowerShell tại thư mục **Bai7** này. Bật Docker Desktop trước.

```powershell
.\scripts\Start-Broker.ps1
.\scripts\Build.ps1
git rev-parse --short HEAD
```

Hai solution đã được build và kiểm tra với **0 warning, 0 error**. Lần đầu cần Internet để restore NuGet.

### PubSubDemo

Mở ba terminal riêng cho subscriber, sau đó terminal thứ tư chạy publisher:

```powershell
.\scripts\Run.ps1 -Project EventSubscriber "order.*"
.\scripts\Run.ps1 -Project EventSubscriber "user.*"
.\scripts\Run.ps1 -Project EventSubscriber "#"
.\scripts\Run.ps1 -Project EventPublisher
```

Theo đúng thứ tự trên, ba bên nhận **3 / 2 / 5** dòng `Nhan`. Chương trình phát không khai báo queue. Subscriber tạo queue riêng, `exclusive=true`, `autoDelete=true`, bind vào exchange topic `demo.events`, dùng ACK thủ công.

```powershell
.\scripts\Run.ps1 -Project EventPublisher dup
.\scripts\Run.ps1 -Project EventPublisher v2
.\scripts\Run.ps1 -Project EventSubscriber "order.#"
.\scripts\Run.ps1 -Project EventPublisher order.created.v2
```

Chạy subscriber ở terminal riêng trước lệnh publisher. Dừng bằng Ctrl+C. Hai tiến trình cùng mẫu dùng cùng tên queue exclusive sẽ bị `RESOURCE_LOCKED`; đây là ca kiểm tra trong PDF. Muốn hai tiến trình cùng nhận bản sao phải tạo hai queue khác tên.

### EduSubmit

Dừng các chương trình trước khi build lại. Mở bốn terminal, chạy theo thứ tự:

```powershell
.\scripts\Run.ps1 -Project Submission.Api
.\scripts\Run.ps1 -Project Notification.Api
.\scripts\Run.ps1 -Project Grading.Worker
.\scripts\Run.ps1 -Project Submission.RealtimeClient
```

Đợi Notification in `SAN SANG` rồi mới nộp bài. Client nối SignalR tới **5300**, đăng ký handler, POST tới **5200** nhận 202, vào nhóm `submission:<id>`, đợi tối đa 15 giây. Bài đầu in `85101`, `Processing`, rồi `SignalR ... score=8, status=Graded`. Điểm dựa trên độ dài câu trả lời sau Trim: ≥80 ký tự→10, ≥40→8, ≥12→6, còn lại→3.

```mermaid
flowchart LR
 C[RealtimeClient] -->|POST bài| A[Submission.Api :5200]
 A -->|job| Q[(edusubmit.grading.jobs)]
 Q --> W[Grading.Worker]
 W -->|submission.graded| X{{edusubmit.submission.events}}
 A -->|submission.received| X
 X --> NQ[(Queue riêng Notification)]
 NQ --> N[Notification.Api :5300]
 N -->|SignalR group submission:id| C
 X --> AQ[(Queue riêng Analytics)]
 AQ --> AN[Analytics.Worker]
```

Worker publish kết quả rồi mới ACK job. Worker không gọi HTTP tới Notification. API vẫn trả trạng thái **Processing** theo mẫu E6-5 trong tài liệu; kết quả **Graded** đọc tại Notification. API có kiểm tra đầu vào bổ sung để thiếu answerText trả 400.

### requests.http

Mở `EventDrivenNotificationSystem/requests.http` bằng VS Code với extension **REST Client**. Bấm Send Request từng ca. `@id=85101` tương ứng bài đầu sau khi bật lại API; nếu đã chạy client thì đổi `@id` theo phản hồi của ca 3. Đợi ít nhất 2 giây trước ca 5.

| Ca | Nội dung | Kết quả đã chạy |
|---|---|---|
| 1 | GET API | 200, có MSSV |
| 2 | GET Notification | 200, có student=dtc245200851 |
| 3 | POST bài hợp lệ | 202 Processing, Location |
| 4 | GET trạng thái API | 200 Processing |
| 5 | GET kết quả Notification | 200 Graded, score=8 |
| 6 | GET kết quả mã 99999 | 404 |
| 7 | GET bài mã 99999 | 404 |
| 8 | JSON thiếu phần cuối | 400 |
| 9 | POST SignalR negotiate | 200, connectionId, availableTransports |
| 10 | GET trực tiếp hub | 400 Connection ID required |
| 11 | Thiếu answerText | 400, không tạo job |

Phản hồi HTTP thật của bộ kiểm thử được lưu ở [http-results.json](kiem-thu/http-results.json). Bộ test kiểm tra trực tiếp mã HTTP và body thay vì chỉ dựa vào ảnh.

## 3. Ảnh chạy đúng

Các ảnh được chụp từ cửa sổ trên máy khi chạy kiểm thử, không dùng ảnh slide. Một số cửa sổ PowerShell hiển thị **log thật của tiến trình** qua Get-Content để ghép các vai trên cùng màn hình; tiêu đề có ghi rõ nguồn log. Hash trong ảnh là commit mã nguồn lúc chạy, không phải commit bổ sung README/ảnh về sau.

| Ảnh | Nội dung |
|---|---|
| B1 | Broker mang hostname MSSV; cổng riêng. ![B1](anh/B1.png) |
| B2 | Publisher và ba subscriber, số nhận 3/2/5. ![B2](anh/B2.png) |
| B3 | Exchange demo.events, bindings còn khi subscriber đang chạy. ![B3](anh/B3.png) |
| B4 | Bốn vai EduSubmit; client nhận kết quả SignalR. ![B4](anh/B4.png) |
| B5 | Connections có Grading.Worker và Notification.Api mang MSSV. ![B5](anh/B5.png) |
| B6 | requests.http và phản hồi GET kết quả 200 Graded. ![B6](anh/B6.png) |
| B7 | Analytics nhận cả received và graded, đếm 1/1. ![B7](anh/B7.png) |

## 4. Bảng phá thử

Các giá trị dự đoán dưới đây xuất phát từ quy tắc routing/queue/idempotency của tài liệu; cột kết quả ghi quan sát thật khi chạy. Những ca dùng biến môi trường/cờ CLI thay cho sửa rồi hoàn tác mã được ghi rõ để dễ tái hiện.

| Ca | Dự đoán | Thao tác | Kết quả thật và giải thích | Ảnh |
|---|---|---|---|---|
| PT1 | Chỉ order.# nhận key ba từ | Giữ order.*, bật order.# rồi phát order.created.v2 | order.# có dòng Nhan, order.* không có sự kiện mới này. `*` khớp đúng một từ; `#` khớp 0 hoặc nhiều từ. | ![PT1](anh/PT1.png) |
| PT2a | Notification tắt nhưng worker vẫn chấm; sự kiện nằm chờ | Notification đã từng chạy để tạo queue; dừng Notification; POST hai bài; giữ worker | Queue edusubmit.notifications.submission-graded Ready=2, Consumers=0. Worker vẫn publish/ACK job. Exchange chuyển tin vào queue đã bind. | ![PT2a](anh/PT2a.png) |
| PT2b | Bật lại sẽ tiêu thụ hai sự kiện tồn | Chạy lại Notification.Api | In hai kết quả, Ready về 0. Queue durable tồn tại khi dịch vụ tắt; khác việc publish trước khi có queue/binding thì tin mất. | ![PT2b](anh/PT2b.png) |
| PT3 | Sai key không có queue phù hợp; client hết thời gian | Dừng worker đúng; chạy scripts/PT3-WrongRoutingKey.ps1, rồi client | Worker in phát submission.grade, không bị broker báo lỗi vì mandatory=false. Binding chỉ nhận submission.graded; client đợi 15 giây rồi timeout. Cờ môi trường thay đúng routingKey tương đương sửa một dòng theo PDF. | ![PT3](anh/PT3.png) |
| PT4a | Xử lý một lần | Subscriber mặc định; publisher dup | Cùng EventId: một dòng Nhan và một dòng Bo qua trung lap. Cả hai lần giao đều ACK. | ![PT4a](anh/PT4a.png) |
| PT4b | Xử lý hai lần | Dừng subscriber; chạy EventSubscriber "order.*" --no-dedup; publisher dup | Cùng EventId in Nhan hai lần. `--no-dedup` bỏ qua đúng khối TryAdd, tương đương comment khối trong PDF. Kết thúc test, mặc định vẫn bật chống trùng. | ![PT4b](anh/PT4b.png) |

Sau PT3 phải dừng worker thử và chạy lại worker bình thường. Bộ kiểm thử đã chạy lại client và xác nhận nhận SignalR trở lại.

## 5. Bài tập bổ sung

**BT1 Analytics.** Mở terminal riêng, chạy trước khi nộp bài:

```powershell
.\scripts\Run.ps1 -Project Analytics.Worker
```

Analytics có queue bền `edusubmit.analytics.submission-events`, bind hai key `submission.received` và `submission.graded`. API publish received sau khi gửi job; worker/Notification giữ giao diện cũ. Với một bài mới, log thống kê 1 đã nhận, 0 đã chấm rồi 1/1. Hai tập ID trong RAM giúp không đếm trùng trong cùng tiến trình. Khởi động lại Analytics làm bộ đếm mất; hệ thống thật cần DB/checkpoint bền.

**BT3 JSONL.** Notification ghi từng sự kiện JSON một dòng bằng File.AppendAllTextAsync, sau đó lưu read model, gửi SignalR và ACK. Tệp mặc định ở `EventDrivenNotificationSystem/src/Notification.Api/bin/Debug/net10.0/notifications.jsonl` và được gitignore. Đổi nơi ghi qua `Notifications__LogPath`.

Đã thử thư mục đích không tồn tại: Notification in lỗi ghi file và `NACK requeue=false`; queue không lặp vô hạn, GET kết quả trả 404. Nếu `requeue=true` cho lỗi đường dẫn/quyền không đổi, cùng tin sẽ quay lại liên tục và chiếm worker. Cách thật nên có dead-letter queue và retry có giới hạn để còn điều tra/phục hồi; bài này không cấu hình DLX nên NACK false sẽ bỏ tin. Nếu ghi file thành công rồi tiến trình sập trước ACK thì vẫn có thể có dòng JSONL trùng khi giao lại.

## 6. Giải thích

1. **Job và event khác nhau thế nào?** Job là yêu cầu làm việc, một job được một worker trong hàng đợi nhận. Event là thông báo việc đã xảy ra. Một event được sao sang mỗi queue có binding phù hợp, nên Notification và Analytics đều nhận bản riêng. Cho hai dịch vụ dùng chung một queue sẽ chia việc, không còn mỗi dịch vụ một bản sao.
2. **Exchange có giữ tin không; vì sao PT2 không mất?** Exchange định tuyến, không lưu tin để chờ subscriber tương lai. PubSub chưa có queue/binding thì mất sự kiện, dù Persistent=true. PT2 có queue durable đã bind, không exclusive/auto-delete, nên khi consumer tắt tin vẫn nằm Ready. Persistent message + durable queue cùng volume giúp qua restart broker; publisher confirms xác nhận broker nhận, không chứng minh dịch vụ đã xử lý.
3. **Vì sao phải chống trùng và vẫn ACK bản trùng?** Worker có thể xử lý/publish xong rồi sập trước ACK, broker sẽ giao lại. Dedup theo EventId giúp tránh lặp tác dụng. Bản trùng vẫn ACK để loại khỏi queue. Sổ RAM mất khi restart; giao dịch thật cần khóa idempotency trong DB cùng transaction với hiệu ứng nghiệp vụ. JSONL/SignalR trong bài chưa bảo đảm exactly-once.
4. **Sửa event v2 có hỏng subscriber cũ không?** Thêm trường Priority vẫn đọc được vì JSON bỏ qua trường lạ. Đổi/xóa trường cũ có thể phá hợp đồng. Cần duy trì phiên bản và tính tương thích, không tự ý đổi nghĩa trường.
5. **RabbitMQ và SignalR đảm nhiệm gì?** RabbitMQ giữ/định tuyến event giữa dịch vụ. SignalR gửi ngay tới client đang kết nối theo group submission:id; không phải kho thông báo bền. Client có REST fallback ngay sau khi vào group để giảm cuộc đua POST–join, và vào lại group sau reconnect. Read model vẫn RAM nên thông báo đã ACK trước lần restart không tự dựng lại từ queue.
6. **Làm API chuyển Processing→Graded mà worker không gọi API?** API thêm queue bền riêng, bind submission.graded, subscriber cập nhật trạng thái/điểm trong DB. Không dùng chung NotificationQueue vì sẽ chia tải. Bản nộp giữ Processing theo đúng kịch bản bắt buộc E6-5; đây là phương án mở rộng.
7. **Giới hạn khi publish job và received liên tiếp?** Hai publish không phải giao dịch nguyên tử. Broker lỗi giữa hai lệnh có thể để job tồn tại nhưng POST thất bại hoặc thiếu event received; client retry có thể tạo bài mới. Bản học tập dùng confirms nhưng chưa có transactional outbox/inbox. Hệ thống thật cần DB + outbox và khóa idempotency.

## 7. Tự kiểm tra và Git cục bộ

Kết quả đã chạy nằm trong [results.json](kiem-thu/results.json), gồm PubSub, key ba cấp, trùng, v2, exclusive, SignalR, HTTP, queue bền và lỗi JSONL. Các ngưỡng điểm 1/11/12/39/40/79/80 ký tự cũng đã được đối chiếu, chi tiết trong [grade-boundaries.json](kiem-thu/grade-boundaries.json). Mẫu JSONL thật: [notifications.sample.jsonl](kiem-thu/notifications.sample.jsonl). Các log tiến trình trong `kiem-thu/logs` được giữ trên máy và gitignore để không đưa log phát sinh vào mã nguồn.

Nếu muốn chạy lại tự động, dừng các chương trình Bài 7 trước:

```powershell
python -X utf8 .\kiem-thu\verify.py --reset-test-broker
```

**Lệnh này reset các queue trên broker Bài 7 riêng tại 15674**, để test bắt đầu từ môi trường sạch. Không hướng test sang broker dùng chung. Bộ test chỉ dừng PID do chính nó tạo; không dừng các ứng dụng khác.

```powershell
git log --oneline
git status --short
git remote -v
```

Có 16 commit triển khai được chuyển nguyên thay đổi vào đúng thư mục cá nhân, sau đó thêm commit thông tin nộp. Ảnh và tài liệu được lưu ở commit sau mã nguồn chạy thử. `.gitignore` loại bin/, obj/, .vs/ và nhật ký phát sinh.

Khi chuyển lịch sử vào đường dẫn nộp của repo lớp, hash commit thay đổi. Bảng [commit-map.json](kiem-thu/commit-map.json) ánh xạ hash gốc sang hash nộp. Hash `dc3c221` xuất hiện trong ảnh thuộc lịch sử gốc, được giữ nguyên trong [ma-nguon-minh-chung.bundle](kiem-thu/ma-nguon-minh-chung.bundle). Có thể kiểm tra bằng `git bundle verify`, hoặc clone bundle vào một thư mục mới để xem mã nguồn đúng lúc chụp.
