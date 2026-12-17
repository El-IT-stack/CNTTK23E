# Kết quả kiểm chứng Bài 6

Ghi nhận từ lượt kiểm tra ngày 17-12-2026. Chỉ các kết quả quan sát trực tiếp bên dưới được ghi là đã kiểm chứng.

## Build

| Solution | Kết quả |
|---|---|
| `TaskQueueDemo/TaskQueueDemo.slnx` | Build succeeded; 0 warnings, 0 errors |
| `AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx` | Build succeeded; 0 warnings, 0 errors |

## RabbitMQ và TaskQueueDemo

- Docker container `edusubmit-rabbitmq` đang chạy; cổng AMQP `5672` mở.
- RabbitMQ liệt kê hai queue `demo.task.queue` và `edusubmit.grading.jobs`; ban đầu `Ready=0`, `Unacked=0`.
- `MessageSender -- 5` gửi đủ `TASK-0001` đến `TASK-0005`; broker xác nhận `Ready=5`, `Unacked=0`, chưa có consumer.
- Worker nhận các việc và ACK; một lượt dừng kiểm thử khi worker đang giữ `TASK-0003`, nên broker giao lại việc đó. Worker khởi động lại đã nhận `TASK-0003` với cờ redelivered, xử lý tiếp các việc còn lại và queue kết thúc ở `Ready=0`, `Unacked=0`.
- Gửi JSON sai định dạng tạo log NACK `requeue=false`; queue kết thúc ở `Ready=0`, `Unacked=0`.
- `PrefetchCount=1` và `autoAck=false` được xác nhận trong log worker khi chạy.
- Sau khi queue cũ rỗng được tạo lại với `x-max-priority=3`, đã enqueue mức 1 rồi mức 3; worker nhận mức 3 trước mức 1 và ACK cả hai. Queue kết thúc `Ready=0`, `Unacked=0`.

## AsyncQueueSubmissionSystem

Với RabbitMQ và API/Worker chạy cục bộ:

| Kiểm tra | Kết quả quan sát |
|---|---|
| `POST /api/submissions` với dữ liệu hợp lệ, `priority=3` | HTTP 202; cấp `submissionId=1001` |
| `GET /api/submissions/1001` | HTTP 200; trạng thái `Processing` |
| `GET /api/submissions/9999` | HTTP 404 |
| `POST` với `answerText` rỗng | HTTP 400 |
| Grading Worker | Chấm submission 1001; log `score=8`, `priority=3`; ACK, queue trở về `Ready=0`, `Unacked=0` |

Kiểm thử priority end-to-end riêng: khi API được khởi động không có Worker, gửi một bài `priority=1` (`SV-NORMAL`) rồi một bài `priority=3` (`SV-URGENT`). RabbitMQ hiển thị `x-max-priority=3`, `Ready=2`; khi bật Worker, log cho thấy `SV-URGENT` (submission 1002) được lấy và ACK trước `SV-NORMAL` (1001). Queue sau xử lý `Ready=0`, `Unacked=0`.

## Chưa được kiểm chứng hoặc chưa hoàn thành

- Không thực hiện lượt thử riêng với `priority=9`, JSON request sai cú pháp, lỗi RabbitMQ khi publish hoặc cạnh tranh nhiều worker trong lượt xác nhận này.
- `GET` tiếp tục trả `Processing` sau khi worker chấm vì kết quả/điểm chưa được lưu ngược về API.
- BT4 mới có phân tích/đề xuất; chưa có `Notification.Worker` hoặc fanout event.
- Không có ảnh chụp màn hình RabbitMQ/API cho Bài 6 trong nguồn hiện tại.
