# TaskQueueDemo — RabbitMQ và Worker Service

## Mục tiêu và luồng

Ví dụ gồm đúng ba project: hợp đồng message, producer console và consumer Worker Service.

~~~text
MessageSender
  └─ JSON UTF-8 → default exchange ("")
       └─ routing key: demo.task.queue
            └─ TaskProcessor (AsyncEventingBasicConsumer)
                 ├─ ACK: xử lý xong, xóa khỏi queue
                 └─ NACK: giao lại khi lỗi tạm thời hoặc loại message hỏng
~~~

Solution là TaskQueueDemo.slnx. Hợp đồng TaskMessage và QueueNames.TaskQueue nằm trong src/Messaging.Contracts.

> Bản PDF được gửi riêng trong Downloads, không nằm trong thư mục Bai6. Trong lượt rà soát này, tài liệu được đọc để đối chiếu phần TaskQueueDemo và bài luyện tập cuối mục; phần EduSubmit phía sau không thuộc phạm vi dự án này. Các phần mã rút gọn được hoàn thiện để chạy được đều nêu ở mục “Diễn giải và hoàn thiện”.

## Điều kiện và trạng thái môi trường đã kiểm tra

Tại thời điểm triển khai:

- .NET SDK 10.0.403 đã có; không cài lại.
- Docker Desktop/Engine hoạt động; không cài lại.
- WSL báo Default Version 2; Docker dùng desktop-linux.
- Container edusubmit-rabbitmq chưa có ở lần kiểm kê đầu, vì vậy đã tạo riêng bằng image rabbitmq:4-management-alpine (Management API trả broker 4.4.0), ánh xạ host 5673 → container 5672 và 15673 → 15672. Không đụng tới event-management-system-rabbitmq-1.
- RabbitMQ Management API tại http://localhost:15673 đã phản hồi. guest/guest chỉ dùng với broker cục bộ này.
- RabbitMQ.Client được ghim ở 7.2.2 trong hai project ứng dụng.

Kiểm tra trên máy:

~~~powershell
dotnet --list-sdks
dotnet --info
docker version
docker ps
docker ps -a --filter "name=edusubmit-rabbitmq"
Test-NetConnection localhost -Port 5673
Test-NetConnection localhost -Port 15673
~~~

Nếu container riêng chưa chạy:

~~~powershell
docker start edusubmit-rabbitmq
docker ps --filter "name=edusubmit-rabbitmq"
~~~

Không chạy docker compose down -v, không xóa volume và không dừng container khác. Trên máy mới, chỉ tạo container riêng nếu Engine sẵn sàng và hai cổng chưa bị chiếm:

~~~powershell
docker run -d --name edusubmit-rabbitmq -p 5673:5672 -p 15673:15672 rabbitmq:4-management-alpine
~~~

## Chạy tuần tự bằng PowerShell

Mở PowerShell tại Bai6\TaskQueueDemo:

~~~powershell
Set-Location "D:\Code_demo\Bai1\CNTTK23E\Giàng Minh Vũ - dtc245200014\Bai6\TaskQueueDemo"
~~~

Nếu đặt ở nơi khác thì thay đường dẫn. Đảm bảo broker chạy và build solution:

~~~powershell
docker ps --filter "name=edusubmit-rabbitmq"
dotnet build .\TaskQueueDemo.slnx
~~~

### 1. Gửi 5 message khi chưa chạy worker

Ở cửa sổ thứ nhất, chạy producer:

~~~powershell
dotnet run --project .\src\MessageSender
~~~

Mặc định producer gửi TASK-0001 đến TASK-0005, tên Cham bai, rồi thoát. Xem Ready/Unacked/Total:

~~~powershell
docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged messages
~~~

Kỳ vọng khi không có consumer: demo.task.queue có Ready=5, Unacked=0, Total=5. Có thể mở http://localhost:15673, đăng nhập guest/guest, vào Queues and Streams → demo.task.queue. Dashboard có thể cập nhật chậm hơn một nhịp.

### 2. Chạy một worker

Ở cửa sổ thứ hai:

~~~powershell
dotnet run --project .\src\TaskProcessor -- --Worker:Name=W1
~~~

Giữ cửa sổ mở. Worker log nhận, xử lý và ACK từng message; mặc định delay 2 giây. Sau khi xong, kiểm tra queue bằng rabbitmqctl; kỳ vọng Ready=0, Unacked=0, Total=0. Dừng worker bằng Ctrl+C.

Đổi số lượng và tên tác vụ:

~~~powershell
dotnet run --project .\src\MessageSender -- 3 "Xu ly don hang"
~~~

### 3. Chạy hai worker đồng thời

Mở hai cửa sổ PowerShell trong TaskQueueDemo và chạy lần lượt:

~~~powershell
dotnet run --project .\src\TaskProcessor -- --Worker:Name=W1
~~~

~~~powershell
dotnet run --project .\src\TaskProcessor -- --Worker:Name=W2
~~~

Giữ cả hai chạy, rồi gửi ít nhất 5 message từ cửa sổ producer:

~~~powershell
dotnet run --project .\src\MessageSender -- 5
~~~

Prefetch=1 giới hạn mỗi worker tối đa một delivery chưa ACK, giúp phân phối công bằng hơn. Log worker cho biết ai nhận message, priority và bộ đếm hoàn tất riêng của từng worker. Kiểm tra Ready/Unacked đều bằng 0 rồi dừng từng worker bằng Ctrl+C.

### 4. Retry và message sai định dạng

Khởi động worker:

~~~powershell
dotnet run --project .\src\TaskProcessor -- --Worker:Name=RetryTest
~~~

Ở cửa sổ khác:

~~~powershell
dotnet run --project .\src\MessageSender -- 1 TEMP-FAIL-ONCE-demo
~~~

Worker mô phỏng lỗi ở lần đầu, NACK requeue=true, sau đó nhận lại và ACK. Tiền tố TEMP-FAIL-ONCE chỉ dành cho minh họa. Để kiểm tra giới hạn, gửi TEMP-FAIL-ALWAYS-demo: worker NACK requeue=true ba lần, lần thứ tư NACK requeue=false và không lặp vô hạn.

Để thử payload JSON hỏng khi worker vẫn chạy:

~~~powershell
$credential = [System.Management.Automation.PSCredential]::new("guest", (ConvertTo-SecureString "guest" -AsPlainText -Force))
$body = @{ properties = @{ content_type = "application/json"; message_id = "POISON-001" }; routing_key = "demo.task.queue"; payload = "not json"; payload_encoding = "string" } | ConvertTo-Json -Depth 4
Invoke-RestMethod -Method Post -Uri "http://localhost:15673/api/exchanges/%2F/amq.default/publish" -Credential $credential -ContentType "application/json" -Body $body
~~~

Worker log lỗi parse và NACK requeue=false. Queue hiện không cấu hình dead-letter exchange nên broker loại message đó; hệ thống thật nên cấu hình DLX/DLQ để giữ message điều tra.

### Dừng an toàn

Nhấn Ctrl+C ở từng cửa sổ worker. Worker hủy consumer và đóng channel; message chưa ACK sẽ được broker giao lại. Producer gửi xong tự thoát. Không cần dừng broker.

## Cấu hình

TaskProcessor/appsettings.json đặt RabbitMQ HostName=localhost, Port=5673; Worker Name=W1, DelaySeconds=2, PrefetchCount=1. MessageSender có appsettings riêng cho host và port.

Thứ tự ưu tiên cấu hình .NET Host: command line > environment variables > appsettings JSON > dự phòng trong code.

PowerShell environment variables (dấu gạch dưới kép ánh xạ dấu hai chấm):

~~~powershell
$env:RabbitMQ__HostName = "localhost"
$env:RabbitMQ__Port = "5673"
$env:Worker__Name = "W2"
$env:Worker__DelaySeconds = "2"
$env:Worker__PrefetchCount = "1"
~~~

Các biến chỉ tồn tại trong cửa sổ PowerShell hiện tại và tiến trình con. Ghi đè worker bằng command line:

~~~powershell
dotnet run --project .\src\TaskProcessor -- --Worker:Name=W2 --RabbitMQ:Port=5673
~~~

Producer nhận số lượng và tên tác vụ theo vị trí. Ví dụ cấu hình cổng từ command line:

~~~powershell
dotnet run --project .\src\MessageSender -- 5 --RabbitMQ:Port=5673
~~~

## Các ý RabbitMQ trong ví dụ

- **Connection và channel:** connection là kết nối TCP dài vòng đời; channel là luồng AMQP nhẹ để khai báo queue, publish, ACK/NACK. Worker dùng một connection singleton và channel riêng; các thao tác settlement được tuần tự hóa.
- **QueueDeclare:** producer và consumer khai báo cùng demo.task.queue với durable=true, exclusive=false, autoDelete=false, arguments=null. Gọi lại cùng thuộc tính là idempotent. Khai báo thuộc tính khác sẽ gây PRECONDITION_FAILED và đóng channel.
- **Durability:** durable giữ queue qua broker restart; exclusive=false cho phép nhiều connection; autoDelete=false giữ queue sau khi consumer rời đi; arguments=null không bật tùy chọn bổ sung.
- **JSON/bytes:** TaskMessage được serialize thành JSON, mã hóa UTF-8 khi publish, rồi giải mã UTF-8 và deserialize khi nhận. ContentType là application/json.
- **Default exchange:** exchange rỗng định tuyến trực tiếp tới queue có tên bằng routing key; tại đây routing key là demo.task.queue.
- **Persistent và MessageId:** producer đặt persistent=true và MessageId=TaskId. Điều này không thay thế publisher confirms hoặc đảm bảo ứng dụng xử lý đúng một lần. ID mẫu bắt đầu lại từ TASK-0001 ở mỗi lần chạy; ứng dụng thật cần ID duy nhất.
- **Worker:** BackgroundService nhận sự kiện ReceivedAsync, dùng autoAck=false và chỉ ACK sau xử lý. QoS/prefetch được đặt sau QueueDeclare, trước BasicConsume. Mỗi worker log Priority và tổng số lần xử lý hoàn tất trong vòng đời của chính tiến trình đó.
- **ACK/NACK:** thành công → ACK đúng delivery tag với multiple=false; lỗi xử lý tạm thời → NACK requeue=true tối đa 3 lần trong vòng đời tiến trình, lần kế tiếp NACK false; JSON hỏng hoặc thiếu trường → NACK false.
- **Recovery và dừng:** connection bật AutomaticRecoveryEnabled, NetworkRecoveryInterval 10 giây. Dừng trước ACK khiến broker giao lại message chưa settle.
- **At-least-once:** worker có thể hoàn tất xử lý nhưng dừng trước khi ACK tới broker, vì vậy cùng message có thể chạy lại. Consumer thực tế nên idempotent theo TaskId. Mẫu này không tuyên bố exactly-once. Bộ đếm retry lưu trong bộ nhớ; worker restart giữa các lần retry sẽ đặt lại bộ đếm. Giới hạn bền vững qua restart cần delivery count hoặc retry/dead-letter topology bền vững, ngoài phạm vi queue cơ bản.

## Phá thử

Các kết quả chưa chạy được ghi rõ, không suy diễn thành quan sát.

| Thao tác | Dự đoán | Kết quả trên máy | Giải thích |
|---|---|---|---|
| Gửi 5 khi chưa có worker | Ready=5, Unacked=0, Total=5 | **Đã quan sát:** API/CLI hiển thị 5, 0, 5 | Queue durable, chưa có consumer. |
| Một worker xử lý hết 5 | Ready=0, Unacked=0, Total=0 | **Đã quan sát:** W1 ACK đủ 5 TaskId; queue 0, 0, 0 | ACK xác nhận hoàn thành. |
| Hai worker, prefetch=1, gửi 5 | Cả hai nhận việc, tổng ACK=5 | **Đã quan sát:** W2 nhận 3, W1 nhận 2; queue 0, 0, 0 | Broker quyết định phân phối thực tế. |
| Bài luyện PI 6.2: Priority và bộ đếm từng worker | In Priority và tăng bộ đếm khi hoàn tất | **Đã quan sát sau rà soát:** PI-W1 nhận 3/hoàn tất 3; PI-W2 nhận 2/hoàn tất 2 | Bộ đếm theo process, không phải số liệu bền vững. |
| TEMP-FAIL-ONCE | NACK requeue một lần, sau đó ACK | **Đã quan sát:** retry 1/3, requeue=True, rồi ACK | Lỗi mô phỏng có chủ ý. |
| TEMP-FAIL-ALWAYS | Tối đa 3 lần requeue, lần thứ tư loại khỏi queue | **Đã quan sát:** 3 lần requeue; lần 4 NACK false; queue về 0 | Giới hạn trong bộ nhớ worker hiện tại. |
| Publish JSON hỏng | NACK requeue=false | **Đã quan sát:** not json bị NACK false; queue 0 | Chưa có DLQ nên message bị loại. |
| Đặt autoAck=true | Broker xóa message ngay khi giao; lỗi sau đó không thể yêu cầu giao lại | **Chưa chạy** | Mã mẫu luôn dùng autoAck=false. |
| Quên ACK với autoAck=false | Message ở Unacked tới khi settle hoặc channel đóng; đóng channel sẽ giao lại | **Chưa chạy** | Có thể kiểm tra Unacked khi channel còn mở. |
| Sai routing key/tên queue | Message không vào queue mục tiêu; mandatory publish có thể trả message không route | **Chưa chạy** | Producer dùng hằng số queue và mandatory. |
| Đổi durable khi khai báo queue đã tồn tại | PRECONDITION_FAILED và channel bị đóng | **Chưa chạy** | Thuộc tính khai báo phải nhất quán. |
| Restart broker | Message persistent trong durable queue còn sau khi broker lên lại | **Chưa chạy** | Không restart để tránh gián đoạn dịch vụ. |
| Tắt broker lúc gửi | Producer báo lỗi kết nối; nếu mất kết nối sau publish, kết quả có thể không xác định | **Chưa chạy** | Không ngắt broker sau khi xác minh hoạt động. |

## Troubleshooting

- **Cổng 5673/15673 bận:** xem PID bằng Get-NetTCPConnection -LocalPort 5673,15673 -State Listen; không chiếm cổng 5672/15672 hoặc dừng container khác.
- **Broker unreachable:** kiểm tra docker ps, docker logs edusubmit-rabbitmq, Test-NetConnection localhost -Port 5673. Nếu container này đã có nhưng dừng, dùng docker start edusubmit-rabbitmq.
- **Docker chưa chạy:** mở Docker Desktop, chờ Engine rồi kiểm tra docker version. Không cài lại Docker nếu đã có.
- **PRECONDITION_FAILED:** kiểm tra thuộc tính queue đã khai báo. Không xóa queue có message cần giữ; chọn queue mới hoặc xử lý dữ liệu có chủ đích.
- **Ready tăng:** chưa có consumer hoặc worker chưa ACK; xem log và tên queue.
- **Unacked tăng:** worker đang xử lý hoặc chưa settle. Đóng channel khi dừng sẽ làm broker giao lại.
- **guest bị từ chối:** dùng localhost:15673 với guest/guest cho broker cục bộ; tài khoản guest thường không cho đăng nhập từ máy từ xa.
- **Sai cổng:** producer in endpoint lúc chạy; mặc định localhost:5673. Kiểm tra RabbitMQ__Port nếu endpoint khác.

## Diễn giải và hoàn thiện so với slide rút gọn

- Dùng API async tương thích RabbitMQ.Client 7.2.2: CreateConnectionAsync, CreateChannelAsync, ReceivedAsync, BasicAckAsync và BasicNackAsync.
- Bổ sung solution/project references, appsettings, kiểm tra tham số, log, dispose connection/channel và báo lỗi kết nối.
- Bổ sung kiểm tra JSON/null/TaskId/TaskName; payload hỏng bị NACK false.
- Hoàn thiện bài luyện PI 6.2: log Priority và đếm số tác vụ hoàn tất theo worker. Thêm retry giới hạn trong bộ nhớ tiến trình và ca TEMP-FAIL-ONCE để kiểm chứng requeue; bộ đếm reset khi process restart như đã ghi rõ.
- Tuần tự hóa ACK/NACK trên channel dùng chung; cancellation trước ACK để message được giao lại.
- Bảng phá thử phân biệt kết quả đã quan sát và chưa chạy.

Không có mật khẩu trong mã nguồn. .gitignore loại bin/, obj/ và .vs/.


