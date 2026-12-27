# Bài 6 — Hàng đợi RabbitMQ và Worker Service

**Sinh viên:** Thào A Chả — dtc245200711  
**PR:** `Bai6 - DTC245200711 - Thào A Chả`

## Thành phần

Có 4 project ứng dụng chạy độc lập (API, worker, sender, processor) và 2 project thư viện hợp đồng dùng chung.

| Solution | Project | Vai trò |
|---|---|---|
| `AsyncQueueSubmissionSystem.slnx` | `Submission.Api` | Nhận bài, kiểm tra dữ liệu, gửi tác vụ chấm vào RabbitMQ và trả `202 Accepted`. |
| `AsyncQueueSubmissionSystem.slnx` | `Grading.Worker` | Nhận tác vụ, chấm mô phỏng, ghi kết quả vào log và ACK sau khi xử lý. |
| `AsyncQueueSubmissionSystem.slnx` | `EduSubmit.Contracts` | Chia sẻ message và DTO giữa API và worker. |
| `TaskQueueDemo.slnx` | `MessageSender` | Gửi message mẫu vào hàng đợi. |
| `TaskQueueDemo.slnx` | `TaskProcessor` | Worker mẫu dùng `BackgroundService`, manual ACK và prefetch. |
| `TaskQueueDemo.slnx` | `Messaging.Contracts` | Chia sẻ message giữa sender và processor. |

## Giải thích (3 câu)

1. `Submission.Api` kiểm tra request, publish message bền vững vào RabbitMQ rồi trả `202 Accepted`; API không đợi worker chấm xong.
2. `Grading.Worker` dùng manual ACK và prefetch 1, vì vậy broker có thể giao lại message nếu worker dừng trước ACK (at-least-once).
3. `Priority` chỉ được truyền và in log, chưa bật priority queue; trạng thái submission lưu trong RAM nên GET vẫn là `Processing` vì bài này chưa có đường phản hồi từ worker về API.

## Chạy trên Windows

Yêu cầu .NET 10 SDK và Docker Desktop đang chạy.

```powershell
docker compose up -d
dotnet run --project AsyncQueueSubmissionSystem/src/Submission.Api
dotnet run --project AsyncQueueSubmissionSystem/src/Grading.Worker
```

Mở terminal riêng cho API và worker. Gửi các request trong [`AsyncQueueSubmissionSystem/requests.http`](AsyncQueueSubmissionSystem/requests.http) bằng REST Client. RabbitMQ Management ở `http://localhost:15672` (`guest` / `guest`); queue của EduSubmit là `edusubmit.grading.jobs`. Tắt broker bằng `docker compose down`.

Để xem competing consumers, chạy từ 2 đến 3 worker đồng thời với `WORKER_NAME=W1`, `W2`, `W3`, gửi 10 request hợp lệ và ghi lại submission ID theo log thật; không có phân phối cố định giữa các worker.

## Requests

`requests.http` có 9 ca: health; POST hợp lệ; xem trạng thái; ID không tồn tại; thiếu `answerText`; JSON sai; priority 3; priority 9; và broker tắt. Kết quả dự kiến được ghi cạnh từng ca trong tệp.

## Bảng phá thử và minh chứng

Mỗi ảnh cần cho thấy thao tác, kết quả, đường dẫn `Thào A Chả - dtc245200711/Bai6` và mã ngắn lấy bằng `git rev-parse --short HEAD`; định dạng PNG/JPG, tối đa 1 MB. Chỉ điền kết quả quan sát sau khi chạy ca tương ứng. Ảnh chưa được tạo sẽ không được tính là minh chứng.

| Mã | Nội dung cần chụp | Dự đoán | Kết quả quan sát | Minh chứng |
|---|---|---|---|---|
| CD1 | Build bốn project ứng dụng | Bốn project ứng dụng build thành công | Đã build từng project riêng: 0 warning, 0 error; chưa chạy worker/broker | `anh/CD1.png` — chưa có |
| CD2 | Gửi request hợp lệ, thấy `202`, sau đó worker nhận và ACK | API trả `202`; worker ghi submission ID và hoàn tất | Chưa đạt: broker không chạy, POST hợp lệ trả `503` | `anh/CD2.png` — chưa có |
| PT1 | Gửi `priority: 9` | API trả `400`, không publish message | Đã quan sát HTTP `400` | `anh/PT1.png` — chưa có |
| PT2 | Dừng RabbitMQ rồi POST bài hợp lệ | API trả `503`; không nhận bài | Đã quan sát HTTP `503` khi RabbitMQ không khả dụng | `anh/PT2.png` — chưa có |
| PT3a | Đặt `GRADING_DELAY_SECONDS=10`, đợi worker nhận bài rồi dừng worker trước ACK | Message chuyển từ Unacked về Ready khi kết nối đóng | Chưa chạy | `anh/PT3a.png` — chưa có |
| PT3b | Khởi động lại worker sau PT3a | Worker ghi `GIAO LAI`, chấm xong ACK; Ready và Unacked về 0 | Chưa chạy | `anh/PT3b.png` — chưa có |
| PT4a | Chạy hai `Grading.Worker` cùng queue rồi gửi nhiều bài | Mỗi message được một worker xử lý; hai worker chia nhau công việc | Chưa chạy | `anh/PT4a.png` — chưa có |
| PT4b | Chứng minh pub/sub bằng fanout exchange và hai queue riêng | Mỗi queue subscriber nhận một bản của sự kiện | Chưa chạy; mã hiện tại chưa cài fanout/subscriber | `anh/PT4b.png` — chưa có |

## Git và PR

Tên PR mới theo yêu cầu: `Bai6 - DTC245200711 - Thào A Chả`. PR phải chỉ chứa thư mục `Thào A Chả - dtc245200711/Bai6/`, không chứa `bin/` hoặc `obj/`, có ít nhất 8 commit và đóng PR cũ. Trạng thái hiện tại của PR/remote chưa xác minh được từ môi trường này.
