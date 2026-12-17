# Bài 6 — RabbitMQ và Worker

Sinh viên: **Dương Văn Thịnh**  
Mã sinh viên: **dtc245200501**

## Chức năng hiện có

Dự án minh họa quy trình nộp bài bất đồng bộ bằng .NET 8 và RabbitMQ:

- API nhận bài và publish job bền vững vào queue có priority 1–3.
- Worker dùng manual acknowledgment và prefetch 1 để xử lý job.
- Worker publish kết quả chấm qua queue kết quả; API cập nhật trạng thái, điểm, worker và thời gian chấm.
- Trạng thái được lưu trong bộ nhớ của API.

## Chạy

Cần .NET 8 SDK và Docker Desktop. Chạy từ thư mục `EduSubmit`:

```powershell
docker compose up -d
dotnet restore
dotnet run --project src/Submission.Api --urls http://localhost:5000
```

Mở terminal khác:

```powershell
dotnet run --project src/Grading.Worker
```

Gửi bài:

```http
POST http://localhost:5000/api/submissions
Content-Type: application/json

{"assignmentId":6,"studentId":"dtc245200501","answerText":"Bài làm của Dương Văn Thịnh","priority":2}
```

Dùng `statusUrl` trong phản hồi để xem trạng thái và điểm.

## Bảng phá thử — dự đoán trước

| # | Tình huống | Dự đoán |
|---|---|---|
| 1 | Gửi bài hợp lệ, RabbitMQ hoạt động | API trả `202 Accepted`, trạng thái ban đầu `Processing`. |
| 2 | Thiếu `studentId` | API trả `400 Bad Request`. |
| 3 | `answerText` rỗng | API trả `400 Bad Request`. |
| 4 | `assignmentId` bằng 0 hoặc âm | API trả `400 Bad Request`. |
| 5 | `priority` ngoài khoảng 1–3 | API trả `400 Bad Request`. |
| 6 | Worker đang chạy và nhận được bài | Worker chấm điểm rồi gửi kết quả vào queue kết quả. |
| 7 | Tra cứu sau khi API nhận kết quả chấm | API trả `Completed`, kèm điểm, tên worker và thời gian chấm. |
| 8 | Tra cứu mã bài không tồn tại | API trả `404 Not Found`. |

## Ghi chú triển khai

Bài làm theo tài liệu Bài 6 về hàng đợi RabbitMQ và Worker. Các dự đoán trong bảng là kế hoạch phá thử, chưa phải kết quả chạy thực tế.

Trạng thái và điểm đang lưu trong RAM; khởi động lại API sẽ làm mất dữ liệu. Công thức chấm điểm hiện tại chỉ dùng làm ví dụ.

