# Bài 7 - Event-driven và Pub/Sub với RabbitMQ

- Họ tên: Phan Thế Vinh
- MSSV: `dtc245200309`
- Lớp: CNTTK23E
- Nhánh: `bai7-dtc245200309`

## 1. Cấu trúc thư mục

- `PubSubDemo/`: demo Pub/Sub dùng topic exchange `demo.events`, gồm 3 project `EventContracts`, `EventPublisher`, `EventSubscriber`.
- `EventDrivenNotificationSystem/`: hệ thống nộp bài EduSubmit gồm 5 project `EduSubmit.Contracts`, `Submission.Api`, `Grading.Worker`, `Notification.Api`, `Submission.RealtimeClient` và file `requests.http`.
- `anh/`: ảnh minh chứng `B1.png` đến `B6.png` và ảnh phá thử `PT1.png`, `PT2a.png`, `PT2b.png`, `PT3.png`, `PT4a.png`, `PT4b.png`.

## 2. Quá trình làm và kiểm thử

### Môi trường (B0)
- Chạy RabbitMQ bằng Docker: container `edusubmit-rabbitmq`, hostname `rmq-dtc245200309`, port `5672` và `15672`.
- Mở `http://localhost:15672` thấy đúng node `rabbit@rmq-dtc245200309` (`P0-1`, `P0-2` đạt).

### Phần 2 - PubSubDemo (P1-P7)
- P1: Tạo solution `PubSubDemo` gồm 3 project (`EventContracts`, `EventPublisher`, `EventSubscriber`), cài `RabbitMQ.Client` `7.2.2`. Test `P1-1` (`0 Warning(s), 0 Error(s)`) và `P1-2` (`PubSubDemo.slnx` có đúng 3 dòng `<Project Path=...>`) đạt.
- P2: Thêm `StudentInfo` (`Mssv = "dtc245200309"`, tiền tố `EVT-0309-...`) và `EventContracts` (`demo.events`, 5 routing key, record `DemoEvent`). Test `P2-1` đến `P2-3` đạt.
- P3: `EventPublisher` kết nối với tên `EventPublisher-dtc245200309`, khai báo topic exchange `demo.events` (`durable: true`). Test `P3-1` đến `P3-4` đạt; lúc đổi tạm sang `Fanout` báo lỗi `406 PRECONDITION_FAILED`. Riêng `P3-5` (dừng container RabbitMQ) chưa chạy để giữ nguyên container `edusubmit-rabbitmq` đang bật.
- P4: `EventPublisher` phát 5 sự kiện mã `EVT-0309-...`. Test `P4-1`, `P4-2`, `P4-3` đạt (5 sự kiện phát lúc chưa có hàng đợi đăng ký đều mất hẳn do exchange không giữ tin).
- P5: `EventSubscriber` tạo queue riêng (`exclusive: true`, `autoDelete: true`) và bind theo pattern. Test `P5-1` đến `P5-4` đạt (`demo.subscriber.order.star` Ready `3`, `demo.subscriber.hash` Ready `5`, tắt subscriber thì queue tự xóa).
- P6: `EventSubscriber` nhận sự kiện rồi gửi `BasicAckAsync`. Test `P6-1` đến `P6-5` đạt (`order.*` nhận 3, `user.*` nhận 2, `#` nhận 5, cùng `EventId` là bản sao, `demo.events` có đủ 3 binding `#`, `order.*`, `user.*`).
- P7: Thêm chống xử lý trùng bằng `ConcurrentDictionary` ở `EventSubscriber` và các chế độ phát `all`, `dup`, `v2`, routing key tùy chọn ở `EventPublisher`. Test `P7-1` đến `P7-3` đạt (lần 2 trùng `EventId` in `Bo qua trung lap`, bản `v2` thêm `Priority` vẫn đọc được không lỗi, mở thêm subscriber thứ hai cùng mẫu `order.*` báo `405 RESOURCE_LOCKED`).

### Phần 3 - EventDrivenNotificationSystem (E1-E9)
- E1: Tạo solution `EventDrivenNotificationSystem` gồm 5 project, đặt port `5200` cho `Submission.Api` và `5300` cho `Notification.Api`. Cài `RabbitMQ.Client` `7.2.2` và `Microsoft.AspNetCore.SignalR.Client` `10.0.15`. Test `E1-1` (`0 Warning(s), 0 Error(s)`) và `E1-2` (`EventDrivenNotificationSystem.slnx` có đúng 5 dòng `<Project Path=...>`) đạt.
- E2: Tạo `StudentInfo.cs` (`dtc245200309`, `SubmissionIdBase = 30900`, bài đầu tiên là `30901`) và `Messages.cs` (`MessagingNames` và các record dùng chung), build 0 lỗi.
- E3: Làm `Submission.Api` (port `5200`, `POST /api/submissions` trả `202 Accepted` với `submissionId: 30901` và đẩy job vào `edusubmit.grading.jobs`) cùng `requests.http` (`@id = 30901`, `studentId = "dtc245200309"`). Test `E3-1` đến `E3-6` đạt (`200`, `202`, `200 Processing`, `404`, `400`, queue Ready `1`).
- E4: Làm `Grading.Worker` nhận job từ `edusubmit.grading.jobs`, chấm bài rồi ack. Test `E4-1`, `E4-2` đạt (`Da cham submission 30901: score=8`); riêng `E4-3` chưa ghi nhận riêng ở Bước 4, đã kiểm chứng lại ở `E6-5` và ca 4 của `requests.http`.
- E5: Cập nhật `Grading.Worker` khai báo topic exchange `edusubmit.submission.events` (`durable: true`) và phát sự kiện `submission.graded` trước khi ack job, build 0 lỗi. Test `E5-1` đến `E5-4` đạt (`Da cham submission 30901: score=8. Da phat event submission.graded.`, exchange `edusubmit.submission.events` có 0 binding, chỉ có 1 queue `edusubmit.grading.jobs`).
- E6: Làm `Notification.Api` (port `5300`) có `BackgroundService` khai báo queue bền `edusubmit.notifications.submission-graded` bind `submission.graded`, lưu vào `NotificationStore` và mở endpoint `GET /api/submissions/{submissionId}/notifications`, build 0 lỗi. Test `E6-1` đến `E6-7` đạt (`GET /` trả `200`, hỏi ngay trả `404`, đợi 3 giây trả `200` `Graded` `score=8`, `99999` trả `404`, `Submission.Api` vẫn trả `200 Processing`, exchange có 1 binding).
- E7: Thêm SignalR hub `SubmissionHub` (`/hubs/submissions`) vào `Notification.Api`, đẩy sự kiện `SubmissionGraded` tới nhóm `submission:{submissionId}` ngay sau khi lưu, build 0 lỗi. Test `E7-1` đến `E7-3` đạt (`POST /hubs/submissions/negotiate?negotiateVersion=1` trả `200` có `connectionId` và 3 transport `WebSockets`, `ServerSentEvents`, `LongPolling`; `GET /hubs/submissions` trả `400 Connection ID required`).
- E8: Làm `Submission.RealtimeClient` kết nối SignalR tới `Notification.Api`, nộp bài `30901` qua `Submission.Api`, gọi `WatchSubmission` và chờ tối đa 15 giây, build 0 lỗi. Test `E8-1` đến `E8-3` đạt (máy khách nhận `SignalR: submission 30901 da cham xong, score=8` sau khoảng 2 giây; tab Connections có `Grading.Worker-dtc245200309` và `Notification.Api-dtc245200309`).
- E9: Hoàn thiện `requests.http` đủ 8 ca kiểm thử chính và ca 9 negotiate kèm dòng mong đợi cho từng ca. Test đủ 9 ca đạt (`200`, `200`, `202`, `200 Processing`, `200 Graded`, `404`, `404`, `400`, `200`).

## 3. Ảnh minh chứng

### B1 - RabbitMQ hostname `rmq-dtc245200309` và trang Overview
![B1 - RabbitMQ Overview](anh/B1.png)

### B2 - Publisher chạy cùng 3 Subscriber (`order.*`, `user.*`, `#`)
![B2 - PubSubDemo 4 terminals](anh/B2.png)

### B3 - Bindings của exchange `demo.events`
![B3 - demo.events Bindings](anh/B3.png)

### B4 - Chạy đồng thời 4 thành phần EduSubmit nhận thông báo SignalR
![B4 - EduSubmit 4 terminals](anh/B4.png)

### B5 - Tab Connections trên RabbitMQ Management
![B5 - RabbitMQ Connections](anh/B5.png)

### B6 - Kiểm thử `requests.http` với phản hồi ca 5 (`200 OK`, `Graded`)
![B6 - requests.http ca 5](anh/B6.png)

## 4. Phá thử (PT1-PT4)

| Ca | Dự đoán trước khi chạy | Kết quả thật | Ảnh | Giải thích |
| --- | --- | --- | --- | --- |
| PT1 | `order.created.v2` có 3 từ nên `order.*` sẽ không nhận được (dấu `*` chỉ khớp 1 từ sau `order.`), còn `order.#` sẽ nhận được (dấu `#` khớp 0 hoặc nhiều từ). | Lúc `16:18:08`, publisher phát `EVT-0309-1bb076` với key `order.created.v2` (`164 byte`). Cửa sổ `order.#` nhận được `EVT-0309-1bb076`, còn cửa sổ `order.*` không in dòng `Nhan` nào. | [PT1.png](anh/PT1.png) | Đúng dự đoán: `order.created.v2` có 3 từ ngăn bằng dấu chấm; dấu `*` chỉ khớp đúng 1 từ sau `order.` nên `order.*` không nhận, còn dấu `#` khớp 0 hoặc nhiều từ nên `order.#` nhận được. |
| PT2 | Tắt `Notification.Api` thì `Grading.Worker` vẫn chấm và phát sự kiện bình thường không lỗi. 2 sự kiện nằm chờ trong queue `edusubmit.notifications.submission-graded` (`Ready = 2`, `Consumers = 0`), bật lại `Notification.Api` thì sẽ nhận bù cả 2. | Khi tắt `Notification.Api`, `Grading.Worker` vẫn chấm xong `30901` (`15:08:42`) và `30902` (`15:08:48`), đều `score=8`, không báo lỗi. Tab Queues hiện `edusubmit.notifications.submission-graded` có `Ready = 2`, `Consumers = 0`. Khi bật lại `Notification.Api` lúc `15:15`, ứng dụng nhận bù ngay cả `30901` và `30902`, hàng đợi về `Ready = 0`, `Consumers = 1`. | [PT2a.png](anh/PT2a.png), [PT2b.png](anh/PT2b.png) | Đúng dự đoán: hàng đợi `edusubmit.notifications.submission-graded` được khai báo bền (`durable: true`, `autoDelete: false`) và đã bind sẵn vào exchange nên giữ lại 2 sự kiện khi `Notification.Api` tắt; khác với `P4-3` lúc chưa từng tạo hàng đợi bind vào exchange nên tin bị mất hẳn. |
| PT3 | Đổi routing key thành `"submission.grade"` (thiếu chữ `d`) thì `Grading.Worker` vẫn báo phát xong không lỗi, do exchange không có queue khớp binding nên bỏ qua tin. `Notification.Api` không nhận được nên `Submission.RealtimeClient` chờ hết 15 giây rồi timeout. | Dòng 93 `Grading.Worker/Program.cs` đổi thành `"submission.grade"`, worker chấm xong `30903` (`15:20:56`, `score=8`) và vẫn in `Da phat event submission.graded.`, không có dòng lỗi nào. `Submission.RealtimeClient` nộp `30903` lúc `15:20:54`, chờ hết 15 giây rồi báo `Qua thoi gian cho thong bao SubmissionGraded.`. | [PT3.png](anh/PT3.png) | Đúng dự đoán: câu `Console.WriteLine` viết cứng tên sự kiện còn lệnh publish gửi với routing key sai và `mandatory: false` nên bên phát không báo lỗi; exchange không thấy binding nào khớp `"submission.grade"` nên bỏ qua tin, `Notification.Api` không nhận được để gửi SignalR. Đã sửa lại về `MessagingNames.SubmissionGradedRoutingKey` sau khi chụp. |
| PT4 | Với chế độ `dup` (phát trùng `EventId`), lúc có `processedIds.TryAdd` thì cùng `EventId` chỉ xử lý 1 lần. Lúc comment bỏ đoạn đó thì không lọc trùng nữa nên sẽ xử lý và in ra 2 lần. | Lần có khối chống trùng (`16:21:39`, `EVT-0309-551ff6`: `158 byte`, `166 byte`): `order.*` in 1 dòng `Nhan` (`lan 1`) và 1 dòng `Bo qua trung lap: EVT-0309-551ff6`. Lần comment khối chống trùng (`16:32:11` và `16:32:12`, `EVT-0309-07a90e`: `158 byte`, `166 byte`): `order.*` in `Nhan` cả 2 lần (`lan 1` và `lan 2 - TRUNG`). | [PT4a.png](anh/PT4a.png), [PT4b.png](anh/PT4b.png) | Đúng dự đoán: RabbitMQ giao tin ít nhất một lần (at-least-once) nên bên nhận cần tự lọc trùng theo `EventId` (`processedIds.TryAdd`) và vẫn ack tin trùng; nếu bỏ chống trùng trong hệ thống thật thì xử lý hai lần sự kiện "đã thanh toán" có thể gây trừ tiền, tạo đơn hoặc gửi hóa đơn hai lần. Đã bỏ comment sau khi chụp. |

### Ảnh phá thử PT1-PT4

![PT1 - So sánh order.* và order.# với order.created.v2](anh/PT1.png)

![PT2a - Hàng đợi bền giữ 2 sự kiện khi tắt Notification.Api](anh/PT2a.png)

![PT2b - Notification.Api bật lại và nhận bù 2 sự kiện](anh/PT2b.png)

![PT3 - Sai routing key submission.grade khiến máy khách timeout 15 giây](anh/PT3.png)

![PT4a - Có khối chống trùng processedIds.TryAdd](anh/PT4a.png)

![PT4b - Đã comment khối chống trùng nên xử lý 2 lần](anh/PT4b.png)
