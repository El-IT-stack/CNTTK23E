# Bài 6 - RabbitMQ và Worker Service

1. API nhận bài và publish job durable vào RabbitMQ; worker dùng prefetch 1 và ACK thủ công để xử lý bất đồng bộ.
2. Khi worker dừng hoặc lỗi, message chưa ACK được giao lại hoặc chuyển sang dead-letter queue; queue durable giữ job khi broker khởi động lại.
3. API lưu trạng thái trong bộ nhớ và trả 202 sau khi publish xác nhận; kết quả chấm được gửi về API qua queue kết quả.

## Chạy ứng dụng

```powershell
dotnet run --project .\Grading.Worker
dotnet run --project .\Submission.Api --urls http://localhost:5000
dotnet run --project .\MessageSender -- "Bai 6 task"
dotnet run --project .\TaskProcessor
```

## Kiểm thử

```powershell
dotnet build .\Bai6.slnx
```

Mở `requests.http` bằng REST Client và chạy lần lượt các ca; mỗi request có dòng `# Mong đợi:` để đối chiếu kết quả.

Solution gồm đúng 4 project: `MessageSender`, `TaskProcessor`, `Submission.Api`, `Grading.Worker`. `.gitignore` .NET loại bỏ `bin/`, `obj/` khỏi Git.

## Chạy đúng

`CD1.png` chụp terminal API và Grading.Worker đang chạy:

![CD1](anh/CD1.png)

`CD2.png` chụp RabbitMQ Management tab Queues với Ready và Unacked:

![CD2](anh/CD2.png)

## Bảng phá thử

| Ca | Thao tác | Dự đoán | Kết quả thực tế | Ảnh |
|---|---|---|---|---|
| PT1 | POST thiếu `answerText` | API vẫn 202; worker lỗi và queue có Unacked 1 | API 202; worker log lỗi và `edusubmit.grading.jobs` Unacked 1 | ![PT1](anh/PT1.png) |
| PT2 | Tắt RabbitMQ rồi POST hợp lệ | API trả 500 `BrokerUnreachableException` | HTTP 500; exception `BrokerUnreachableException` | ![PT2](anh/PT2.png) |
| PT3 | Tắt worker giữa lúc chấm, bật worker khác | Unacked 1 chuyển Ready 1 và log `GIAO LAI` | Unacked 1 -> Ready 1; worker mới nhận lại message | ![PT3a](anh/PT3a.png) ![PT3b](anh/PT3b.png) |
| PT4 | Tắt worker, nộp 3 bài, bật lại | Ready 3 giảm về 0 sau khi worker xử lý | Ready 3 -> 0; 3 message được ACK | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |
