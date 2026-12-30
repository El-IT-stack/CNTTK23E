# Bài 6 — Hàng đợi, RabbitMQ và Worker Service

**Sinh viên:** Dương Thị Khánh Linh · **MSSV:** dtc245200858 · **Lớp:** CNTTK23E

Tài liệu đối chiếu: `E:\Bai6_Hang-doi-RabbitMQ-Worker_Bai-giang.pdf`, bài giảng TS. Dương Thu Mây. Yêu cầu kiểm tra bổ sung của sinh viên (đặc biệt thiếu `answerText` phải trả 400) được áp dụng khi có ví dụ scaffold trong slide chưa kiểm tra trường này.

## Chạy

Yêu cầu .NET 10 SDK và Docker Desktop. RabbitMQ Management: `docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management` (guest/guest). Mở `TaskQueueDemo/TaskQueueDemo.slnx` hoặc `AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx`. API chạy tại `http://localhost:5000`; ca REST ở `AsyncQueueSubmissionSystem/requests.http`.

## Phần 1 — TaskQueueDemo

`Messaging.Contracts` định nghĩa `QueueNames.TaskQueue = "demo.task.queue"` và `TaskMessage`. `MessageSender` gửi JSON UTF-8 persistent vào default exchange; chạy mặc định gửi 5 việc, đối số `tam-thoi` thử nack/requeue, `hong` gửi JSON hỏng, số thứ hai nhận priority 1..3. `TaskProcessor` là `BackgroundService`, dùng QoS/prefetch 1 và manual ack: JSON lỗi bị nack bỏ, lỗi tạm ở lần giao đầu nack requeue, xử lý thành công mới ack. Khi dừng host, worker ghi tổng việc đã xử lý và nack.

Kiểm chứng thật: RabbitMQ 3-management chạy trong Docker; gửi 5 việc khi chưa có consumer cho `Ready=5`, `Unacked=0`. Bật worker thì cả 5 được xử lý, ACK và queue về 0. Gửi `tam-thoi 2` ghi nhận một redelivery rồi xử lý thành công. Gửi `hong` bị loại, không requeue. Log kiểm chứng: `anh/taskqueue-sender-worker.txt`.

## Phần 2 — EduSubmit

API cấp ID từ 1001, lưu trạng thái ban đầu trong `ConcurrentDictionary`, publish `GradingJobMessage` persistent vào `edusubmit.grading.jobs`. Worker chấm theo `AnswerText.Trim().Length`: từ 80 ký tự: 10; từ 40: 8; từ 12: 6; ngắn hơn: 3. Worker chạy với manual ACK và chỉ ACK sau khi chấm xong. Worker chỉ in điểm, không gửi kết quả ngược về API; theo phạm vi Bài 6, trạng thái vẫn là `Processing` sau khi chấm. Luồng cập nhật kết quả thuộc phần mở rộng/Bài 7.


### Cơ chế tin cậy RabbitMQ trong mã nguồn

| Thành phần | Queue durable | Message persistent | Prefetch | Xác nhận |
|---|---|---|---|---|
| TaskQueueDemo sender/worker | `QueueDeclareAsync(durable: true)` | `BasicProperties.Persistent = true` | `Worker:PrefetchCount`, mặc định 1 | `autoAck: false`; JSON lỗi NACK bỏ, lỗi tạm NACK requeue, thành công ACK |
| EduSubmit API/worker | API và worker cùng khai báo `edusubmit.grading.jobs` durable | Publisher đặt `Persistent = true` | `BasicQosAsync(0, 1, false)` | Worker mặc định `autoAck=false`, ACK sau khi chấm |

Các thiết lập này tách việc gửi/nhận, giữ job khi worker ngừng, giới hạn số job đang xử lý chưa ACK và cho broker giao lại nếu worker bị dừng giữa chừng.
### Vì sao trả 202 Accepted?

API đã nhận và xếp việc nhưng chưa có kết quả chấm tại thời điểm trả lời. `200 OK` biểu thị tác vụ đã xử lý và có kết quả; `201 Created` phù hợp khi tài nguyên đã được tạo hoàn tất. `202 Accepted` kèm `Location`/`statusUrl` báo client hỏi trạng thái sau.

### Luồng 5 bước

```text
Sinh viên -> Submission.Api -> RabbitMQ -> Grading.Worker -> ACK
   POST       cấp ID, 202      publish       nhận và chấm     broker xóa
```

`Ready` là số message đang chờ consumer; `Unacked` là message đã giao nhưng chưa ACK/NACK. Khi worker bận, Unacked tăng; khi worker tắt trước ACK, broker đưa message trở lại Ready và worker khác có thể nhận với cờ `Redelivered`. RabbitMQ Management: `http://localhost:15672`.

### BT2 — 3 competing consumers, 10 bài chạy thật

| Worker | Submission được chấm | Số bài |
|---|---|---:|
| W1 | 1002, 1005, 1008 | 3 |
| W2 | 1001, 1004, 1007, 1010 | 4 |
| W3 | 1003, 1006, 1009 | 3 |
| **Tổng** | **1001–1010, không trùng** | **10** |

RabbitMQ giao từng message cho một consumer sẵn sàng; các worker cạnh tranh cùng một queue nên không cố định worker nào nhận bài nào. Kết quả xác nhận tổng Ready/Unacked cuối là 0/0, ba consumer. Log đầy đủ: `anh/edusubmit-3-worker-bt2.txt`.

### BT4 — Notification.Worker

Nếu Notification.Worker cùng nghe queue grading, nó cạnh tranh với Grading.Worker; mỗi message chỉ được giao cho một bên nên có bài không được chấm. Muốn cả hai dịch vụ nhận bản sao sự kiện, dùng fanout exchange với queue riêng cho từng consumer (Bài 7).

### Phá thử (4 ca theo yêu cầu chấm)

Chạy `./anh/capture-pt.ps1 PT1`, rồi lần lượt PT2, PT3, PT4 trong PowerShell tại thư mục `Bai6`. API phải chạy ở cổng 5000, RabbitMQ Management ở cổng 15672. PT3/PT4 chỉ chạy khi Ready=0 và Unacked=0; script tự dừng các tiến trình `Grading.Worker` hiện có, còn consumer khác phải dừng trước. Script in đường dẫn repo và mã commit ngắn, thực hiện request, chờ trạng thái queue và lưu ảnh PNG. Nếu phiên PowerShell không truy cập được desktop, script yêu cầu chụp bằng `Win + Shift + S` và lưu đè đúng tên. Mỗi ảnh phải đọc được và không quá 1 MB. Chụp ảnh sau commit mã nguồn; thêm ảnh ở một commit minh chứng riêng để mã commit hiển thị xác định đúng phiên bản được chạy.

| Ca | Thao tác | Dự đoán | Kết quả cần ghi nhận khi chạy | Giải thích | Ảnh minh chứng |
|---|---|---|---|---|---|
| PT1 | Gửi POST thiếu `answerText` | `400 Bad Request` | API trả 400; không publish job | API kiểm tra trường bắt buộc trước khi publish | ![PT1](./anh/PT1.png) |
| PT2 | Dừng RabbitMQ khi API còn chạy, sau đó POST hợp lệ | `500 Internal Server Error` (`AlreadyClosedException`/`BrokerUnreachableException`) | Chụp status 500; script tự khởi động lại broker sau khi lưu ảnh | API không thể publish khi broker dừng | ![PT2](./anh/PT2.png) |
| PT3 | Gửi một bài, dừng W1 giữa lúc chấm rồi bật W2 | `Unacked=1` khi W1 xử lý; sau khi W1 dừng, W2 nhận lại và ghi `GIAO LAI` | So sánh queue và log W2 trước/sau redelivery | Manual ACK giữ message để broker giao lại khi consumer mất kết nối trước ACK | ![PT3a](./anh/PT3a.png) ![PT3b](./anh/PT3b.png) |
| PT4 | Tắt worker, gửi 3 bài, bật lại worker | `Ready=3`, sau đó `Ready=0` | Chụp queue trước và sau khi worker xử lý đủ 3 bài | Queue durable và message persistent giữ bài chờ consumer | ![PT4a](./anh/PT4a.png) ![PT4b](./anh/PT4b.png) |

Kết quả phải khớp với ảnh thực tế sau khi chạy script. Không để placeholder hoặc ảnh cũ của ca khác ở các tên trên.

## Minh chứng

Log build, queue, REST và worker nằm trong `./anh/*.txt`. Trước khi nộp, cần có đủ `CD1.png`, `CD2.png`, `PT1.png`, `PT2.png`, `PT3a.png`, `PT3b.png`, `PT4a.png`, `PT4b.png` trong thư mục này. Để chuẩn bị CD1, mở hai terminal tại thư mục repo (đường dẫn có tên và MSSV):

```powershell
dotnet run --project Bai6/AsyncQueueSubmissionSystem/src/Submission.Api
$env:WORKER_NAME = 'W1'; dotnet run --project Bai6/AsyncQueueSubmissionSystem/src/Grading.Worker
```

Log chạy các ca phá thử: `./anh/PT3-W1.log`, `./anh/PT3-W2.log` (giao lại), và `./anh/PT4-W1.log` (chấm ba bài).

Chạy `./anh/capture-cd.ps1 CD1` khi hai terminal đang chạy; chạy `./anh/capture-cd.ps1 CD2` khi RabbitMQ Management đang mở tại `http://localhost:15672/#/queues` và nhìn rõ Ready/Unacked. Sắp cửa sổ cạnh nhau để ảnh toàn màn hình có cả kết quả, đường dẫn repo/MSSV và mã commit. Có thể dùng `Win + Shift + S`, nhưng phải lưu đúng tên và chụp màn hình máy tính, không chụp bằng điện thoại.
