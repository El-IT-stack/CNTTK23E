# Bài 6 – Phần 2: TaskQueueDemo

Ví dụ này minh họa đúng luồng hàng đợi trong bài giảng:

`Producer mở connection/channel → khai báo queue → gửi JSON → Worker nhận → xử lý → ACK sau khi xong`.

## 1. Chạy RabbitMQ

Nếu máy chưa có RabbitMQ, chạy container theo lệnh thực hành:

```powershell
docker run -d --hostname rabbit --name rabbitmq `
  -p 5672:5672 -p 15672:15672 `
  rabbitmq:3-management
```

RabbitMQ mặc định dùng `guest/guest` tại `localhost:5672`.

## 2. Build

Chạy trong `C:\Code_demo\Bai6\TaskQueueDemo`:

```powershell
dotnet build TaskQueueDemo.slnx
```

## 3. Thực hành

Mở terminal 1:

```powershell
dotnet run --project .\src\Worker
```

Mở terminal 2:

```powershell
dotnet run --project .\src\Producer -- 5
```

Tham số `5` là số thông điệp JSON cần gửi. Worker dùng `prefetch=1`, `autoAck=false` và chỉ `BasicAckAsync` sau `Task.Delay` mô phỏng xử lý hoàn tất. Nếu xử lý lỗi, thông điệp được `NACK` và đưa lại queue.
