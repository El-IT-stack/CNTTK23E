# Bài 6 - Xử lý bất đồng bộ với hàng đợi và Worker Service

- Sinh viên: Phạm Bảo Lâm | MSSV: dtc245200287 | Lớp: CNTTK23E
- Giảng viên: TS. Dương Thu Mây
- Yêu cầu: .NET 10, RabbitMQ.Client 7.2.2, RabbitMQ Management tại `http://localhost:15672`.

## 1. Cấu trúc

- `TaskQueueDemo/`: solution gửi/nhận task với `Messaging.Contracts`, `MessageSender` và `TaskProcessor`.
- `AsyncQueueSubmissionSystem/`: API chấp nhận bài, RabbitMQ và `Grading.Worker` chấm nền.
- `capture-steps.ps1`: build, kiểm tra broker, chạy các kịch bản và lưu log/ảnh vào `anh/`.

Khởi động RabbitMQ (Docker Desktop):

```powershell
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Chạy kiểm chứng từ thư mục `Bai6`:

```powershell
.\capture-steps.ps1
```

Script không xóa/purge queue hiện có. Kết quả queue có thể bao gồm message còn lại từ lần chạy trước; log ghi số đo và trạng thái quan sát được. Để xem queue, mở RabbitMQ Management, vào **Queues and Streams**, chọn `demo.task.queue` hoặc `edusubmit.grading.jobs`.

## 2. TaskQueueDemo

`MessageSender` mặc định gửi 5 message persistent vào queue durable `demo.task.queue`. Host mặc định là `localhost`, có thể thay bằng `RabbitMQ__HostName`. Tham số `--priority 1|2|3` đưa mức ưu tiên vào payload; queue demo không khai báo `x-max-priority`, do đó đây là dữ liệu message, chưa phải cam kết RabbitMQ sắp thứ tự xử lý theo ưu tiên.

```powershell
dotnet run --project .\TaskQueueDemo\src\MessageSender -- --priority 3
dotnet run --project .\TaskQueueDemo\src\MessageSender -- tam-thoi
dotnet run --project .\TaskQueueDemo\src\MessageSender -- hong
```

`tam-thoi` gửi task có tên chứa từ khóa lỗi tạm: worker nack/requeue ở lần giao đầu và xử lý khi giao lại. `hong` gửi nội dung không phải JSON để worker nack không requeue. Worker dùng `autoAck: false`, `prefetchCount` mặc định bằng 1 và in tổng số xử lý thành công/nack khi dừng.

## 3. AsyncQueueSubmissionSystem

API nghe tại `http://localhost:5000`; xem các ca gọi trong [`AsyncQueueSubmissionSystem/requests.http`](./AsyncQueueSubmissionSystem/requests.http). `RabbitMQ:HostName` đọc từ `appsettings.json` (có thể override bằng `RabbitMQ__HostName`). Mã submission đầu tiên là `1001`; store và trạng thái chỉ tồn tại trong bộ nhớ của tiến trình API.

### Vì sao POST trả `202 Accepted`?

API chỉ xác nhận request hợp lệ và đã đưa job vào queue; thời điểm đó worker chưa hoàn thành chấm điểm, nên `200 OK` sẽ dễ bị hiểu nhầm là đã xử lý xong. `201 Created` phù hợp khi tài nguyên đã được tạo như kết quả chính của request; ở đây request được tiếp nhận để xử lý bất đồng bộ, vì vậy `202 Accepted` cùng `Location`/`statusUrl` là ngữ nghĩa phù hợp. Hệ thống demo trả `Processing` khi đọc status; nó chưa lưu điểm hoặc chuyển trạng thái sang `Completed`.

### Luồng message

```text
Sinh viên
    | POST /api/submissions
    v
Submission.Api -- validate, cấp ID, publish persistent --> RabbitMQ
                                                            |
                                                            v
                                              Grading.Worker nhận/chấm nền
                                                            |
                                                            v
                                                  BasicAck sau khi chấm
```

1. Sinh viên gửi JSON; API từ chối JSON lỗi, thiếu `studentId`/`answerText` hoặc `priority` ngoài 1..3 bằng `400`.
2. API cấp ID, tạo `GradingJobMessage` và publish vào queue durable `edusubmit.grading.jobs`.
3. API trả `202 Accepted` với đường dẫn tra trạng thái; API không chờ worker.
4. Worker nhận thủ công (QoS 1), tính điểm từ độ dài `AnswerText.Trim()` và ghi log.
5. Sau khi hoàn tất delay/chấm điểm, worker gửi ACK. JSON không hợp lệ hoặc job null bị NACK không requeue.

### RabbitMQ Management

- **Ready**: message đang chờ một consumer nhận; khi không chạy `Grading.Worker`, số này tăng sau POST hợp lệ.
- **Unacked**: message đã giao cho consumer nhưng chưa ACK/NACK. Nếu worker chết trước ACK, RabbitMQ sẽ giao lại message khi channel/connection đóng.

### BT2 - competing consumers (3 worker, 10 bài)

Mỗi worker `W1`, `W2`, `W3` đăng ký consumer trên cùng queue với prefetch 1. RabbitMQ phân phối message đang sẵn sàng cho consumer còn khả năng nhận; mỗi message được một worker trong nhóm xử lý, không phải cả ba worker cùng nhận message đó. Thời gian xử lý và lịch nhận quyết định phân chia, nên số bài trên mỗi worker không cố định qua các lần chạy.

| Worker | Số bài | Kết quả chạy |
|---|---:|---|
| W1 | Đọc từ log thật | Script ghi `edusubmit-3-worker-bt2.txt` |
| W2 | Đọc từ log thật | Script ghi `edusubmit-3-worker-bt2.txt` |
| W3 | Đọc từ log thật | Script ghi `edusubmit-3-worker-bt2.txt` |
| **Tổng** | **10** | Cần chạy script khi RabbitMQ hoạt động để điền số đo thực tế |

Môi trường tạo bài hiện không có RabbitMQ/Docker khả dụng, do đó không bịa số phân phối. Script khởi chạy ba worker và gửi 10 bài, ghi từng kết quả thực tế vào file log để hoàn thiện bảng sau khi chạy.

### BT4 - Notification.Worker

Nếu `Notification.Worker` cùng consume queue `edusubmit.grading.jobs`, nó sẽ cạnh tranh với `Grading.Worker`: mỗi message được giao cho một consumer, không tự động được broadcast cho cả hai. Notification có thể nhận job chấm điểm và ngược lại, nên dùng sai queue sẽ bỏ qua công việc chuyên trách. Bài 7 nên publish một event sau khi chấm xong vào `fanout` exchange; các queue riêng của grading và notification sẽ nhận bản sao độc lập.

## 4. Bảng phá thử

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| POST thiếu `answerText` | `400 Bad Request` | `400` (smoke test API) | API kiểm tra chuỗi bắt buộc trước khi cấp ID/publish. |
| POST JSON hỏng | `400 Bad Request` | `400` (smoke test API) | `JsonException` được ánh xạ thành lỗi request. |
| Tắt RabbitMQ rồi POST hợp lệ | `500` do `BrokerUnreachableException` | `500` (smoke test khi RabbitMQ tắt) | Publisher không giả lập thành công; lỗi kết nối được chuyển thành lỗi HTTP 500 và ghi log. |
| Khai báo lại cùng queue với `durable: false` | RabbitMQ báo `PRECONDITION_FAILED` / channel đóng | Chưa chạy (RabbitMQ không khả dụng) | Queue đã tồn tại với thuộc tính durable khác; phải giữ cấu hình nhất quán hoặc xóa queue trong môi trường thử nghiệm riêng. |
| Bật `autoAck: true`, dừng worker giữa xử lý | Message có thể mất, không được giao lại | Chưa chạy (RabbitMQ không khả dụng) | Broker đã coi message hoàn tất ngay khi giao, trước khi nghiệp vụ xử lý xong. Mã nộp bài dùng manual ACK để tránh hành vi này. |

## 5. Minh chứng ảnh

Ảnh chưa được tạo trong phiên làm việc headless. Chạy `.\capture-steps.ps1` trên máy có desktop để script thử chụp màn hình; nếu không chụp được tự động, mở đúng cửa sổ/bước rồi dùng **Win + Shift + S**, lưu ảnh vào `Bai6\anh\` đúng tên dưới đây:

- ![RabbitMQ Ready](./anh/buoc1-rabbitmq-ready.png)
- ![Build hai solution](./anh/buoc2-build.png)
- ![Task queue sender và worker](./anh/taskqueue-sender-worker.png)
- ![EduSubmit 202 Accepted](./anh/edusubmit-202-ready.png)
- ![Worker chấm bài](./anh/edusubmit-worker-cham.png)
- ![Ba worker chia bài](./anh/edusubmit-3-worker-bt2.png)
- ![Giao lại message](./anh/edusubmit-giao-lai-bt3.png)

Log kết quả `.txt` do script tạo trong `anh/` là dữ liệu đo thực tế; bảng nào còn ghi “Chưa chạy” cần được cập nhật sau lần chạy thành công trên máy có RabbitMQ.
