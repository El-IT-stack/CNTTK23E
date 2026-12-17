# Bài 6: Xử lý bất đồng bộ với RabbitMQ

**Đàm Văn Việt — dtc245200682**  
Email: dtc245200682@ictu.edu.vn · GitHub: Viet0810  
Môn: Phát triển ứng dụng phân tán · Giảng viên: TS. Dương Thu Mây  
Ngày thực hành: 17/12/2026

Bài nộp: [PR #287](https://github.com/PTUDPTK23/CNTTK23E/pull/287), nhánh `bai6-dtc245200682`.

Bài làm gồm TaskQueueDemo để thử gửi, nhận công việc và EduSubmit để chuyển việc chấm bài sang worker. Khi nộp bài, API gửi công việc vào RabbitMQ rồi trả về 202. Worker lấy bài ra chấm sau, nên có thể tắt worker mà API vẫn nhận bài được khi broker đang chạy.

[Xem ảnh thực hành](ANH-MINH-CHUNG.md). Ảnh và log được lưu trong thư mục `evidence/`.

## Chuẩn bị và chạy chương trình

Máy cần .NET SDK 10, Docker Desktop chạy Linux containers. Các cổng sử dụng là 5000 cho API, 5672 cho AMQP và 15672 cho trang quản trị RabbitMQ. Lần chạy này dùng SDK 10.0.403, RabbitMQ.Client 7.2.2, Docker Engine 29.9.2 và RabbitMQ 3.13.7.

Mở PowerShell trong thư mục bài (`D:\ptudpt\bai6` trên máy em):

```powershell
docker compose up -d --wait
dotnet build TaskQueueDemo/TaskQueueDemo.slnx
dotnet build AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx
```

Vào http://localhost:15672, đăng nhập `guest / guest`. Container của bài tên `bai6-rabbitmq`. Compose dùng volume để giữ dữ liệu broker khi dừng/bật lại. Nếu cổng đã được dùng thì kiểm tra chương trình đang chạy trước khi bật thêm container.

```text
TaskQueueDemo/
  src/Messaging.Contracts/     Hợp đồng TaskMessage và tên queue
  src/MessageSender/           Console gửi công việc
  src/TaskProcessor/           Worker Service xử lý công việc
AsyncQueueSubmissionSystem/
  src/EduSubmit.Contracts/     Hợp đồng bài nộp và công việc chấm
  src/Submission.Api/          API nhận bài, trả 202 và đọc trạng thái
  src/Grading.Worker/          Worker chấm bài
  src/Notification.Worker/     Consumer dùng để thử BT4
  requests.http
evidence/                     Ảnh, log và kết quả kiểm tra
```

## TaskQueueDemo

Khi chưa bật worker, gửi 5 việc:

```powershell
dotnet run --project TaskQueueDemo/src/MessageSender -- 5
```

Trong tab Queues, `demo.task.queue` hiện Ready=5, Unacked=0. Sau đó mở hai terminal:

```powershell
dotnet run --project TaskQueueDemo/src/TaskProcessor -- --Worker:Name=W1
```

```powershell
dotnet run --project TaskQueueDemo/src/TaskProcessor -- --Worker:Name=W2
```

Hai worker chia nhau xử lý. Mỗi worker chỉ giữ một việc chưa xác nhận vì đặt prefetch=1. Xử lý xong mới ACK; lỗi tạm thì NACK và đưa lại vào queue; thông điệp hỏng thì NACK, không đưa lại. Worker kế thừa BackgroundService, connection được dùng lâu dài và Host quản lý lúc khởi động/dừng.

Các lệnh thử thêm:

```powershell
dotnet run --project TaskQueueDemo/src/MessageSender -- 1 tam-thoi
dotnet run --project TaskQueueDemo/src/MessageSender -- hong
dotnet run --project TaskQueueDemo/src/MessageSender -- 3 gap 3
```

`tam-thoi` mô phỏng lỗi ở lần nhận đầu. Khi được giao lại, worker xử lý tiếp. `hong` gửi JSON hỏng để thử nhánh NACK không requeue. Lệnh cuối gửi ba việc priority=3; mỗi việc được xử lý khoảng một giây. Log có timestamp ghi được lần lượt 1,015 giây, 1,006 giây và 1,013 giây giữa lúc nhận và ACK.

Cấu hình worker nằm trong `appsettings.json`. Có thể đổi bằng `RabbitMQ__HostName`, `Worker__Name`, `Worker__DelaySeconds`, `Worker__PrefetchCount` hoặc đối số dòng lệnh. Ctrl+C để dừng; chương trình có phần in tổng số việc và số lần NACK. Sender từ chối số lượng ngoài 1–1000, priority ngoài 1–3 và trả mã thoát 1 khi nhập sai hoặc không kết nối được broker.

## EduSubmit

Giữ RabbitMQ chạy, mở terminal API:

```powershell
dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api -- --urls http://localhost:5000
```

Mở [requests.http](AsyncQueueSubmissionSystem/requests.http) bằng REST Client để gửi các ca thử. Có thể gửi từ PowerShell:

```powershell
$body = @{ assignmentId=1; studentId='dtc245200682'; answerText='Hang doi tach roi producer va consumer ve thoi gian.'; priority=3 } | ConvertTo-Json
$accepted = Invoke-RestMethod http://localhost:5000/api/submissions -Method Post -ContentType application/json -Body $body
$accepted
Invoke-RestMethod ("http://localhost:5000" + $accepted.statusUrl)
```

POST thành công trả 202, header Location và JSON gồm `submissionId`, `status: Processing`, `statusUrl`. Sửa biến `@submissionId` trong requests.http theo mã vừa nhận. Terminal worker chạy bằng:

```powershell
$env:WORKER_NAME='W1'
dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
```

Worker giả lập chấm hai giây rồi ghi log và ACK. Điểm tính theo độ dài câu trả lời: từ 80 ký tự được 10, từ 40 được 8, từ 12 được 6, ngắn hơn được 3. Đây là chấm mô phỏng, chưa kiểm tra đúng sai nội dung bài.

BT1 thêm Priority ở cuối hai record, mặc định là 1. API nhận 1–3 và trả 400 nếu sai. Worker in priority trong log. Trường này chưa làm RabbitMQ xếp việc ưu tiên thực sự; muốn làm vậy cần cấu hình `x-max-priority` cho queue và đặt thuộc tính Priority khi publish.

## Luồng xử lý và những điểm cần chú ý

```mermaid
sequenceDiagram
    participant C as Client
    participant A as Submission.Api
    participant Q as RabbitMQ
    participant W as Grading.Worker
    C->>A: 1. POST bài nộp
    A->>A: 2. Kiểm tra dữ liệu, cấp mã bài
    A->>Q: 3. Publish công việc JSON
    Q-->>A: Xác nhận nhận thông điệp
    A-->>C: 4. 202 + Location + statusUrl
    Q->>W: 5. Giao việc cho worker chấm
    W->>Q: ACK khi làm xong
```

Client gọi API bằng HTTP/JSON, API và worker nối RabbitMQ bằng AMQP. Producer dùng default exchange `""`, routing key là tên queue. Cả hai phía khai báo queue durable, message gửi với Persistent=true. API chờ broker xác nhận nhận việc nhưng không chờ worker chấm, vì vậy trả **202 Accepted**. 200 kèm điểm chỉ phù hợp khi đã chấm xong. Ready là số việc đang chờ giao; Unacked là số việc đã giao nhưng chưa được worker xác nhận.

Bài này giữ luồng một chiều như yêu cầu thực hành: worker chấm xong chỉ ghi log, nên GET vẫn trả Processing. Chưa có vòng cập nhật điểm từ worker về API. Store API dùng bộ nhớ, khởi động lại thì mất trạng thái và mã bài bắt đầu lại; dữ liệu bền trong RabbitMQ không thay thế cho CSDL của API.

ACK thủ công giúp broker giao lại việc nếu worker tắt trước khi làm xong. Tuy nhiên, nếu đã xử lý mà chưa kịp ACK thì việc có thể bị làm lại. Cơ chế này là at-least-once; muốn chống trùng phải lưu khóa công việc/kết quả ở ứng dụng. Với lỗi tạm kéo dài, cần thêm giới hạn retry và dead-letter queue để tránh lặp mãi. Khi broker timeout, có trường hợp chưa biết chắc thông điệp đã được nhận hay chưa; hệ thống thật cần idempotency và outbox/CSDL.

## Kết quả chạy thử

Hai solution build được, đều 0 lỗi và 0 cảnh báo. Bộ `verify.py` đạt 19 kiểm tra; `verify-broker.py` đạt 4 kiểm tra. Có log riêng cho từng tiến trình và JSON kết quả trong `evidence/`.

Khi tắt worker rồi nộp ba bài, API vẫn trả 202, queue giữ Ready=3. Bật worker thì ba bài được chấm tiếp. Lần POST đầu mất 2367,20 ms do khởi tạo/kết nối; hai lần sau là 22,23 và 22,89 ms. Đây là thời gian đo ở client trên máy thực hành, không phải thời gian chấm.

Với lượt nộp bốn bài riêng, cả bốn lần trả 202 và Ready=4. Sau khi bật worker có đủ bốn dòng `Da cham`, Ready và Unacked đều về 0. [Ảnh kết quả](ANH-MINH-CHUNG.md).

### BT2: Ba worker cùng chấm 10 bài

| Worker | Mã bài đã chấm | Số bài |
|---|---|---:|
| W1 | 1004, 1007, 1010, 1013 | 4 |
| W2 | 1005, 1008, 1011 | 3 |
| W3 | 1006, 1009, 1012 | 3 |

Tổng 10 mã khác nhau, không bị chấm trùng trong lượt thử này. Ba worker cùng queue nên chia việc, không nhận cả ba bản sao. Prefetch=1 khiến worker nhận việc tiếp theo sau khi ACK. Lần chạy khác có thể chia khác 4/3/3. Dữ liệu tại [bt2.json](evidence/bt2.json).

Để thử lại, mở ba terminal, đặt WORKER_NAME lần lượt W1/W2/W3 rồi chạy Grading.Worker và gửi 10 bài.

### BT3: Tắt worker trước ACK

Worker Victim nhận bài 1014. Lần thử này đặt `GRADING_DELAY_SECONDS=300` để đủ thời gian chụp ảnh rồi ngắt khi đang chấm. Trước ngắt Ready=0, Unacked=1; sau ngắt Ready=1, Unacked=0. Worker Replacement nhận lại bài 1014, log có `GIAO LAI`, sau đó chấm và ACK.

Muốn chạy lại, đặt `$env:GRADING_DELAY_SECONDS='300'` trước khi chạy worker. Sau khi ngắt, xóa biến bằng `Remove-Item Env:GRADING_DELAY_SECONDS` rồi bật worker mới. [Ảnh trước ngắt](evidence/bt3-before-kill.png), [ảnh sau ngắt](evidence/bt3-after-kill.png), [log giao lại](evidence/grading-redelivery.log).

### BT4: Notification nghe chung hàng đợi

Chạy thêm `dotnet run --project AsyncQueueSubmissionSystem/src/Notification.Worker` rồi gửi bốn bài. Grading nhận 1015, 1017; Notification nhận 1016, 1018. Hai bên chia nhau nên hai bài do Notification lấy chỉ được ghi nhật ký, không được chấm.

Cách sửa là để Grading chấm từ queue công việc, sau đó phát sự kiện SubmissionGraded vào fanout exchange. Notification và Audit có queue riêng cùng bind vào exchange đó; mỗi bên nhận một bản sự kiện. Không để hai loại nhiệm vụ khác nhau cạnh tranh cùng queue chấm bài. Notification.Worker trong bài chỉ bật lúc thử BT4.

## Phá thử

Dự đoán trước khi chạy được ghi trong [DU-DOAN.md](DU-DOAN.md).

| Thao tác | Dự đoán | Kết quả thực tế | Giải thích |
|---|---|---|---|
| POST thiếu answerText | 400, không vào queue | 400, queue không tăng | Kiểm tra dữ liệu trước publish |
| POST priority 9 | 400 | 400, báo chỉ nhận 1–3 | Priority không hợp lệ |
| POST JSON `{ abc` | 400 | 400 | Không đọc được JSON đầu vào |
| POST studentId trắng | 400 | 400 | Kiểm tra chuỗi rỗng/trắng |
| POST assignmentId=0 | 400 | 400 | Mã bài tập không hợp lệ |
| GET mã không tồn tại | 404 | 404 | Store không có mã này |
| Gửi thông điệp `hong` | Bị loại khỏi queue | NACK requeue=false | Dữ liệu hỏng không thử lại |
| Gửi việc `tam-thoi` | Được giao lại | NACK requeue=true, GIAO LAI rồi ACK | Mô phỏng lỗi chỉ ở lần đầu |
| Ngắt worker trước ACK | Việc về Ready | Ready/Unacked từ 0/1 thành 1/0 | Broker giao lại việc chưa xác nhận |
| Notification chung queue | Chia nhau | Hai bài chấm, hai bài chỉ ghi nhật ký | Một queue không broadcast |
| Tắt broker rồi POST | 503 trong thời hạn chờ | 503 sau 4131,66 ms | Không xác nhận nhận bài khi chưa gửi được |
| Bật lại broker có việc đang chờ | Việc persistent còn | Ready=1 sau restart, worker chấm tiếp | Queue durable và message persistent |

## Trả lời câu hỏi

- Hàng đợi khác RPC ở chỗ giữ thông điệp giữa hai bên. Producer và worker không cần cùng hoạt động; RPC thường yêu cầu bên được gọi đang chạy và bên gọi phải chờ.
- Ba hạn chế của xử lý đồng bộ là phụ thuộc thời gian, khó chịu tải đột biến và tác vụ dài giữ request. Queue giữ việc khi worker tắt, đệm tải và đưa việc dài ra nền. Hàng đợi không làm một lần chấm hai giây tự nhanh hơn.
- Nhiều consumer chung queue chia việc. `autoAck:false` để chỉ xóa việc sau khi xử lý xong. Nếu worker tắt trước ACK thì broker giao lại, nên không bảo đảm exactly-once.
- HTTP POST/GET vẫn là đồng bộ giữa client và API. Phần chấm chạy sau qua queue là bất đồng bộ. API trả 202 vì mới nhận trách nhiệm, chưa có điểm.
- Worker gọi API để báo điểm thì dễ bổ sung nhưng phải biết địa chỉ API và xử lý lúc API tắt. Phát sự kiện qua fanout tách các bên tốt hơn và thêm consumer mà không sửa worker.
- Khi tồn hàng nghìn bài, cần theo dõi tuổi của việc trong queue, thêm worker theo tài nguyên, dùng backpressure khi quá tải. Không nên âm thầm bỏ bài đã được tiếp nhận; priority cần có quy định để tránh bài thường chờ quá lâu.

| Tiêu chí | REST nội bộ | gRPC | Hàng đợi |
|---|---|---|---|
| Kiểu giao tiếp | Request–response | Request–response, streaming | Bất đồng bộ qua broker |
| Bên gọi chờ | Có | Có | Chờ broker nhận, không chờ chấm |
| Dịch vụ xử lý tắt | Lỗi | Unavailable | Việc chờ trong queue, broker vẫn phải chạy |
| Mở rộng | Cân bằng tải | Cân bằng tải | Thêm competing consumers |
| Hợp đồng/phụ thuộc | Endpoint, HTTP/JSON | Endpoint, proto | Tên queue và message |
| Vận hành | Đơn giản hơn | HTTP/2, sinh mã | Broker, lưu bền, ACK, retry |

## Nhật ký thực hành

Ban đầu Docker chưa chạy nên chưa kết nối được RabbitMQ. Sau khi bật Docker Desktop, em tạo container riêng, build hai solution rồi thử gửi/nhận. Một lượt thử bị broker dừng với SIGTERM; bật lại thì các bài còn được chấm tiếp, log phục hồi nằm ở `recovery-drain.log`.

Lần đầu thử ngắt worker, thời gian chấm 30 giây không đủ để chụp ảnh trước khi hoàn thành. Em tăng lên 300 giây cho riêng thí nghiệm đó và chạy lại. Lượt đầy đủ sau cùng đã đạt 19 kiểm tra, rồi thử thêm tắt/bật broker và các mốc gửi năm việc, bốn bài 202, priority 3. Các số liệu trong báo cáo lấy từ những lượt chạy đã hoàn thành.

Để kiểm tra tự động, đóng API/worker đang mở, giữ broker chạy và để hai queue rỗng:

```powershell
python verify.py
python verify-broker.py
```

Script từ chối chạy nếu có việc tồn và không tự purge. `verify-broker.py` chủ động dừng/bật riêng container `bai6-rabbitmq`. Python 3.13 dùng cho kiểm tra; muốn chụp lại ảnh cần `pip install playwright`, Microsoft Edge trên Windows và chạy `capture-evidence.py` theo hướng dẫn trong mục ảnh. Không chạy các script cùng lúc vì dùng chung queue/cổng API.

## Nội dung đã hoàn thành

| Hạng mục | Kết quả kiểm tra |
|---|---|
| Chương trình (4 điểm) | Hai solution build 0 lỗi; TaskQueueDemo gửi/nhận; API 202; worker chấm; Priority hợp lệ và 400 khi sai |
| requests.http (2 điểm) | 11 ca, gồm thành công, 400, 404 và hướng dẫn thử khi broker tắt |
| Giải thích (2 điểm) | Luồng năm bước, 202, Ready/Unacked, bảng ba worker và BT4 |
| Phá thử (1 điểm) | Bảng bốn cột có dự đoán và kết quả, gồm thiếu answerText |
| Git/PR (1 điểm) | Có hơn tám commit theo các bước; tình trạng nộp ghi riêng trong GIT-STATUS.md |

Lịch sử commit dùng đúng tên/email sinh viên, bỏ qua bin/obj. Bài nộp đặt trong `Đàm Văn Việt - dtc245200682/Bai6/`, nhánh `bai6-dtc245200682`. Trạng thái push và PR xem [GIT-STATUS.md](GIT-STATUS.md).
