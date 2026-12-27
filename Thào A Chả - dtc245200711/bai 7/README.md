# Bài 7 – Event-driven và pub/sub

- Sinh viên: Thào A Chả
- MSSV: DTC245200711
- MSSV dùng trong chương trình: DTC245200711
- Bốn số cuối: 0711. Mã bài nộp đầu tiên: 71101.
- Hostname RabbitMQ: rmq-dtc245200711.

## Cấu trúc

- PubSubDemo: publisher và các subscriber theo mẫu topic.
- EventDrivenNotificationSystem: Submission.Api, Grading.Worker, Notification.Api, Submission.RealtimeClient và Analytics.Worker.
- anh: ảnh minh chứng khi có.
- ketqua: kết quả kiểm thử thực tế.

## Chạy

Cần .NET 10 và Docker Desktop. Từ thư mục Bai7, chạy RabbitMQ trong một terminal.

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200711 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Mở http://localhost:15672 để xem Overview, Exchanges, Queues và Connections. Lệnh trên xóa dữ liệu broker khi dừng container.

Trong PubSubDemo, mở mỗi lệnh trong một terminal riêng.

```powershell
dotnet run --project src/EventSubscriber -- "order.*"
dotnet run --project src/EventSubscriber -- "user.*"
dotnet run --project src/EventSubscriber -- "#"
dotnet run --project src/EventPublisher
dotnet run --project src/EventPublisher -- dup
dotnet run --project src/EventPublisher -- v2
```

Trong EventDrivenNotificationSystem, mở các lệnh trong terminal riêng.

```powershell
dotnet run --project src/Submission.Api
dotnet run --project src/Notification.Api
dotnet run --project src/Grading.Worker
dotnet run --project src/Analytics.Worker
dotnet run --project src/Submission.RealtimeClient
```

Dùng requests.http với REST Client trong VS Code. Khởi động lại Submission.Api để mã đầu tiên trở về 71101. Ca 5 cần chờ chấm xong sau ca 3. Trạng thái của Submission.Api vẫn là Processing theo thiết kế của bài.

## Phá thử – dự đoán trước khi chạy

| Ca | Dự đoán | Giải thích dự kiến |
| --- | --- | --- |
| PT1 | order.# nhận order.created.v2, order.* không nhận. | * khớp đúng một từ, # khớp không hoặc nhiều từ. |
| PT2 | Khi Notification.Api dừng, hai sự kiện chờ ở hàng đợi bền. Khi bật lại, chúng được xử lý. | Hàng đợi đã được bind và tồn tại khi dịch vụ dừng. |
| PT3 | Worker vẫn phát được với routing key sai, máy khách hết thời gian chờ. | Exchange không có binding khớp nên sự kiện không đến hàng đợi thông báo. |
| PT4 | Khi bật chống trùng, một EventId được xử lý một lần. Khi tắt, nó được xử lý hai lần. | Mỗi lần giao cần được nhận diện theo EventId để tránh lặp tác vụ. |

Kết quả thực tế và giải thích được bổ sung sau khi chạy trong ketqua.

## BT3

Notification.Api ghi mỗi sự kiện vào notifications.jsonl ở thư mục chạy của ứng dụng trước khi ack. Nếu ghi thất bại do lỗi I/O, tin bị nack với requeue=false. Đưa lại ngay vào hàng đợi có thể tạo vòng lặp khi lỗi ghi kéo dài. Trong hệ thống thực tế nên có chính sách xử lý tin lỗi và theo dõi lỗi phù hợp.

## Thảo luận

Để Submission.Api chuyển Processing sang Graded, API có thể đăng ký một hàng đợi riêng cho submission.graded rồi cập nhật kho trạng thái khi nhận sự kiện. Worker tiếp tục chỉ phát sự kiện.

## Kết quả kiểm thử

Hai solution đã build với .NET 10, đều đạt 0 lỗi và 0 cảnh báo. Lượt kiểm thử tự động với RabbitMQ thực tế đạt 33/33 nhóm kiểm tra. Kết quả chi tiết nằm trong ketqua/ket-qua.json và các tệp .log cùng thư mục.

| Nhóm | Kết quả quan sát |
| --- | --- |
| P0 | RabbitMQ hiển thị rabbit@rmq-dtc245200711. |
| P2–P5 | Hợp đồng có 5 routing key. Exchange topic được khai báo. Hàng đợi order.* có 3 tin, # có 5 tin. |
| P6–P7 | Subscriber nhận 3/2/5 tin. Tin trùng được bỏ qua, bản v2 đọc được, kết nối thứ hai tới hàng đợi exclusive bị từ chối. |
| E3–E7 | API trả 202 với mã 71101. Notification.Api trả 200 và điểm 8 sau khi chấm. Ca JSON lỗi trả 400. Hub negotiate trả 200. |
| E8–E9 | Máy khách nhận SignalR. Các ca HTTP trả đúng trạng thái mong đợi. |
| BT1, BT3 | Analytics.Worker nhận submission.received và submission.graded. Nhật ký đã ghi vào notifications.jsonl, bản sao nằm trong ketqua. |

P3-5 được thử bằng một cổng không có broker để quan sát BrokerUnreachableException. Lượt thử này không dừng toàn bộ RabbitMQ.

## Kết quả phá thử

- PT1 đạt. order.created.v2 chỉ đến order.#, subscriber order.* không nhận. Routing key có ba từ nên không khớp mẫu hai từ.
- PT2a đạt. Khi Notification.Api dừng, RabbitMQ ghi nhận Ready 2 và Consumers 0. PT2b đạt, khi chạy lại API cả hai thông báo đều truy vấn được. Hàng đợi bền đã tồn tại và được bind trước khi API dừng.
- PT3 đạt. Worker phát vào submission.grade và máy khách hết 15 giây chờ. Không có binding khớp với routing key sai. Biến Demo__RoutingKey chỉ dùng để mô phỏng ca này, mặc định là submission.graded.
- PT4a đạt. Cùng EventId được nhận một lần và lần sau được ghi là trùng. PT4b đạt, khi tắt chống trùng bằng Demo__DisableDedup=true, subscriber xử lý cả hai lần. Trong hệ thống thanh toán, việc xử lý lặp có thể làm ghi nhận hoặc thu tiền hai lần.

## Minh chứng

Thư mục anh chứa B1–B7 và PT1, PT2a, PT2b, PT3, PT4a, PT4b. B1 và B3 là ảnh RabbitMQ Management. B2, B4, B6, B7 và PT1 là ảnh chụp trang hiển thị bản ghi chạy thực tế. B5, PT2a, PT2b, PT3, PT4a và PT4b là ảnh bản ghi được dựng từ dữ liệu kiểm thử, có nhãn nguồn trên ảnh. Các ảnh này chưa có bố cục terminal hoặc VS Code như tài liệu yêu cầu.

VS Code đã có humao.rest-client 0.25.1. requests.http được kiểm tra bằng HTTP tự động. Nếu cần đúng bố cục ảnh nộp bài, có thể mở các terminal theo hướng dẫn và chụp lại trực tiếp.

## Chạy lại kiểm thử

Sau khi build hai solution, chạy kiemthu.py bằng Python khi RabbitMQ đang hoạt động. Bộ kiểm thử giả định broker sạch và sử dụng cổng 5200, 5300. Nó khởi động và dừng các tiến trình ứng dụng do nó tạo. Hãy lưu dữ liệu broker cần giữ trước khi tạo lại container theo bước 0.

minhchung.py pub và minhchung.py edu giữ các tiến trình chạy để xem RabbitMQ. Nhấn Ctrl+C để dừng. kiemtra_pt3.py chạy riêng ca sai routing key. evidence_server.py hiển thị bản ghi trên http://localhost:8765. tao_ban_ghi.py tạo lại các ảnh bản ghi từ ketqua, cần Pillow.

Các biến Demo__ExchangeType, Demo__Port, Demo__BindOnly, Demo__DisableDedup và Demo__RoutingKey phục vụ các ca minh họa. Không đặt các biến này khi chạy bình thường.
