# Bài 7 – Event-driven và Pub/Sub

**Sinh viên:** Phạm Văn Dương  
**MSSV:** DTC245200859 (`dtc245200859` trong code)  
**Thư mục:** `C:\Code_demo\CNTTK23E-fork\Phạm Văn Dương - dtc245200859\Bai7`

## Nội dung

- `PubSubDemo`: topic exchange `demo.events`, 3 subscriber theo `order.*`, `user.*`, `#`, publisher 5 sự kiện và chống xử lý trùng.
- `EventDrivenNotificationSystem`: Submission.Api → RabbitMQ job queue → Grading.Worker → topic event → Notification.Api → SignalR client.
- `anh`: 12 ảnh chụp cửa sổ PowerShell thật, đặt tên theo các bước B1–B7 và PT1–PT4.

## Kiểm tra đã chạy

- `dotnet build --no-restore` trong `PubSubDemo`: thành công, 0 lỗi. NuGet có cảnh báo không truy cập được nguồn dữ liệu lỗ hổng (`NU1900`).
- `dotnet build --no-restore` trong `EventDrivenNotificationSystem`: thành công, 0 lỗi; cùng cảnh báo `NU1900`.
- Pub/Sub: subscriber `order.*` nhận 3 sự kiện, `user.*` nhận 2, `#` nhận 5; `dup` bị bỏ qua lần hai; phiên bản 2.0 được nhận.
- EduSubmit: client nộp mã bài `85901`; Notification.Api gửi kết quả SignalR, điểm 8.
- 8 ca HTTP: 200, 200, 202, 200, 200, 404, 404, 400.
- PT1–PT4: wildcard `order.#` nhận sự kiện v2; hàng đợi giữ hai sự kiện khi Notification.Api tắt; routing key sai không được định tuyến và client hết giờ; EventId trùng bị bỏ qua.

## Ảnh

Các tệp trong `anh` là ảnh chụp cửa sổ PowerShell thật. Có một ảnh cho mỗi bước PT1–PT4; B2 có thêm ảnh riêng cho publisher. Tên ảnh dùng mã bước, không gắn MSSV vào tên tệp.

## Chạy

Bật RabbitMQ theo lệnh ở mục 1.3 trong PDF, sau đó chạy từng project như lệnh ở Phụ lục 3. MSSV đã điền trong code.
