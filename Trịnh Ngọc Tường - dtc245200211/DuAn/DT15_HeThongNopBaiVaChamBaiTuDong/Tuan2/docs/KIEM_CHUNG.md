# Kiểm chứng Tuần 2

Ngày chạy: **23/12/2026 (Asia/Saigon)**. Các dòng timestamp UTC trong output còn là 22/12/2026.

## Phạm vi kiểm tra

| Nhóm | Môi trường | Kết quả |
|---|---|---|
| Build SignalR | .NET SDK 10.0.405, `dotnet build realtime/Realtime.csproj` | 0 lỗi, 0 cảnh báo |
| REST/GraphQL/dữ liệu | Node.js 24.19.0 + pg-mem, HTTP thực trên cổng tạm | 6 test đạt |
| gRPC | HTTP/2/Protobuf thật, runner được tiêm để kiểm tra hợp đồng | 5 test đạt |
| SignalR | ASP.NET Core Hub trong tiến trình thật + Node SignalR client | 1 test đạt |
| Build/khởi động cụm | Docker Engine 29.9.3, Compose, PostgreSQL 18, RabbitMQ 4 | Các dịch vụ build và chạy được |
| Pipeline Python/JavaScript | PostgreSQL + RabbitMQ + worker + gRPC + sandbox + SignalR thật | Xem output tích hợp bên dưới |
| Chịu lỗi | Tắt worker/broker, ba worker, ngắt trước ACK, vượt thời gian | Xem output chịu lỗi bên dưới |

## Kiểm thử tự động

Chạy `dotnet build realtime/Realtime.csproj`, sau đó `npm.cmd test`.

- Đăng nhập đúng/sai; token bắt buộc; role; DTO, Content-Type, JSON sai, UUID sai và tài nguyên không có.
- 202 tạo bài cùng outbox khi broker offline; owner lấy từ token; user khác không xem được; testcase ẩn không bị công bố.
- Lưu cùng kết quả hai lần không nhân bản chi tiết; không ghi đè điểm đã hoàn tất bằng kết quả giao lại.
- GraphQL chọn đúng trường, alias, biến, field tính toán; lỗi field/cú pháp/operation/biến/giới hạn AST.
- gRPC thật trả ACCEPTED/WRONG_ANSWER/INVALID_ARGUMENT; deadline, cancel; runtime thiếu trả UNAVAILABLE.
- SignalR thật từ chối user không sở hữu bài; chỉ phát tới nhóm đăng ký; relay không key bị 403; kết nối lại rồi join lại và REST đọc được.

Output: [unit-tests.txt](unit-tests.txt).

pg-mem không mô phỏng đầy đủ khóa và concurrency của PostgreSQL. Do đó test đơn vị không đủ chứng minh transaction khi nhiều tiến trình chạy; bộ kiểm tra Compose bổ sung kiểm chứng DB/broker thật. Test SignalR khởi động .NET child process nên cần build trước.

## Kiểm thử toàn hệ thống

```powershell
docker pull python:3.13-alpine
docker pull node:22-alpine
docker compose up --build -d
npm.cmd run test:integration
```

Script đăng nhập, nối SignalR **qua proxy API**, lấy sáu bài tập, nộp mã nguồn thật, đọc kết quả DB qua REST, kiểm tra GraphQL count và sự kiện realtime. Python và JavaScript đều phải `ACCEPTED`, 10 điểm. Đây là bài tính tổng minh họa, không phải kiểm định chất lượng kiến trúc mã nguồn sinh viên.

Output: [integration-tests.txt](integration-tests.txt).

`npm.cmd run test:lifecycle` kiểm tra PostgreSQL thật: GraphQL tạo/đóng/xóa đề, REST POST 201 + Location, PUT lặp, PATCH, DELETE 204, GET 404 và xung đột 409. Đề tạm được xóa sau test. Output: [lifecycle-tests.txt](lifecycle-tests.txt).

`docker compose exec -T grader node scripts/grpc-demo.js` chạy bốn kiểu gRPC trên sandbox thật. Stream hai chiều bắt buộc nhận phản hồi đầu **trước khi** client half-close; sau đó nhận phản hồi thứ hai và kết thúc đúng. Output: [grpc-four-modes.txt](grpc-four-modes.txt). Xử lý input stream bằng pause/resume và chuỗi promise giữ thứ tự, tránh xử lý đồng thời không giới hạn.

Pipeline integration kiểm tra fanout: cùng một ID bài nộp phải xuất hiện ở cả `audit` lẫn `notification`. Đây là pub/sub qua hai queue, khác các worker chấm cạnh tranh trên một queue. Log thật: [pubsub-evidence.txt](pubsub-evidence.txt).

## Chịu lỗi và mở rộng worker

```powershell
node scripts/resilience.js
```

Script chỉ thao tác cụm Compose `dt15-tuan2` của dự án. Sau khi chạy, broker được bật và worker đưa về một instance.

| Ca | Dự đoán trước | Tiêu chí kiểm tra tự động |
|---|---|---|
| Worker tắt | POST vẫn 202, bài PENDING; bật lại nhận và chấm | PENDING trước khi bật; sau đó ACCEPTED |
| Broker tắt | 202 do DB+outbox đã commit; health 503; reconnect gửi tiếp | PENDING khi tắt, ACCEPTED sau khi bật |
| Ba worker, sáu bài đồng thời | Sáu bài được xử lý, tỷ lệ chia tùy lịch | Sáu ACCEPTED, đúng 18 chi tiết testcase trong DB |
| Kill worker sau khi nhận việc, trước ACK | Broker giao lại, bài vẫn hoàn tất | Log nhận đúng ID trước SIGKILL; bật worker, bài ACCEPTED; bắt buộc có redelivered:true cho đúng ID |
| Vòng lặp vô hạn | Container bị dừng theo time limit, không treo worker | WRONG_ANSWER với cả ba chi tiết TIME_LIMIT_EXCEEDED |

Output: [resilience-tests.txt](resilience-tests.txt), [log worker thật](worker-evidence.txt) có `redelivered:true` cho bài bị ngắt trước ACK. ID bài nộp trong output có thể dùng để đối chiếu DB. Không cam kết phân phối cố định 4–3–3; không dùng số liệu slide làm bằng chứng.

## Giới hạn của kết luận

Đã kiểm tra các luồng trên môi trường cục bộ. Chưa benchmark quy mô lớp học, chưa thử mất điện/đầy đĩa/cluster failover, chưa kiểm định sandbox để chạy trên hạ tầng dùng chung. Không khẳng định exactly-once hoặc độ trễ cố định. Các tài khoản demo, HTTP nội bộ và Docker socket được mô tả trong README để người triển khai hiểu phạm vi sử dụng.
