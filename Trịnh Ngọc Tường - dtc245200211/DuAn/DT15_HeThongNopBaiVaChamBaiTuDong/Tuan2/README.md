# DT15 · Hệ thống nộp bài và chấm bài tự động · Tuần 2

**Trịnh Ngọc Tường · DTC245200211 · CNTT K23E**

Mốc nộp dự án là **Tuần 2**; phạm vi kiến thức tích hợp là **Bài 1 đến Bài 6**, theo sáu tài liệu người dùng cung cấp. Hai cách đánh số này độc lập. Đây là bản chạy riêng của dự án trong đúng đường dẫn nộp; các bản thử nghiệm Node.js ở `DuAn/backend`, `DuAn/frontend` được giữ nguyên.

Bản nộp đầy đủ bổ sung CRUD đề bài và testcase, GraphQL mutation/quan hệ lồng, cả bốn kiểu gọi gRPC, bốn phạm vi gửi SignalR và hai consumer pub/sub độc lập. Đối chiếu từng kiến thức trong [ma trận bao phủ sáu bài](docs/MA_TRAN_6_BAI.md).

## Khởi chạy

Yêu cầu Docker Desktop chạy Linux containers; lần đầu cần Internet để tải image và dependencies.

```powershell
cd 'DuAn/DT15_HeThongNopBaiVaChamBaiTuDong/Tuan2'
docker pull python:3.13-alpine
docker pull node:22-alpine
docker compose up --build -d
```

Mở **http://localhost:5080**. Sinh viên: `tuongdtc / 123`; giảng viên: `giangvien / 123`. Broker: http://localhost:15682, `autograder / local-demo-password`. Đây là dữ liệu demo cục bộ. Copy `.env.example` thành `.env` để thay khóa trước khi triển khai môi trường khác.

Chọn bài → nộp Python hoặc JavaScript → nhận HTTP 202 cùng mã bài → worker gọi gRPC chấm trong container riêng → ghi kết quả → SignalR cập nhật màn hình. Giảng viên xem tất cả bài nộp; sinh viên chỉ xem bài của mình. Mỗi bài có hai testcase công khai và một testcase ẩn, tổng 10 điểm.

Giảng viên có bảng quản lý để tạo/sửa/đóng/mở/xóa đề, thêm testcase trước khi có bài nộp và phát thông báo chung. Mỗi sự kiện chấm bài được cả `audit` và `notification` ghi nhận qua hai queue riêng, hiển thị ở mục Nhật ký và thông báo.

```powershell
docker compose logs --tail 40 api worker grader realtime
docker compose up -d --scale worker=3
docker compose stop
docker compose start
```

Volume PostgreSQL/RabbitMQ giữ dữ liệu khi dừng. Không dùng `down -v` nếu muốn giữ bài nộp.

## Kiến trúc và nội dung đến bài 6

```mermaid
flowchart LR
    Browser[Trình duyệt] -->|REST + GraphQL| API[Node.js API]
    Browser <-->|SignalR qua proxy| Hub[ASP.NET Core Hub]
    Hub -->|kiểm tra quyền theo dõi| API
    API -->|transaction bài nộp + outbox| DB[(PostgreSQL)]
    API -->|outbox + publisher confirm| MQ[(RabbitMQ)]
    MQ -->|jobs / prefetch 1| Worker[Worker 1..N]
    Worker -->|gRPC / HTTP2 / Protobuf| Grader[Dịch vụ chấm]
    Grader --> Sandbox[Container chạy mã nguồn]
    Worker -->|result confirm rồi ACK job| MQ
    MQ -->|results| API
    API -->|commit điểm trước khi ACK result| DB
    API -->|sự kiện tối thiểu| Hub
    API -->|SubmissionGraded / fanout| Fanout[Exchange dt15.events.v1]
    Fanout --> Audit[Consumer audit / queue riêng]
    Fanout --> Notification[Consumer notification / queue riêng]
    Audit --> DB
    Notification --> DB
```

| Bài | Kiến thức được áp dụng | Vị trí |
|---|---|---|
| 1 | Ranh giới tiến trình, hợp đồng và MEP; nhiều thành phần giao tiếp qua thông điệp | Sơ đồ trên; `contracts/`; `docs/LY_THUYET_VA_AP_DUNG.md` |
| 2 | REST tài nguyên, DTO, stateless; 200/202/400/401/403/404/413/415/503; Location; xét lỗi trước dữ liệu | `src/app.js`, `frontend/app.js`, `requests.http` |
| 3 | **SignalR thật**: Hub, Group, Caller, IHubContext; reconnect, join lại và REST đối soát | `realtime/Program.cs`, `frontend/app.js` |
| 4 | GraphQL SDL, query, biến, alias, resolver, trường tính toán, validation, giới hạn truy vấn và batching | `src/graphql.js` |
| 5 | gRPC nội bộ HTTP/2 + Protobuf; unary, server streaming, client streaming, bidi; deadline, hủy, backpressure | `contracts/grading.proto`, `src/grading-service.js`, `scripts/grpc-demo.js` |
| 6 | RabbitMQ durable/persistent; worker cạnh tranh; prefetch=1; ACK sau confirm; reconnect; retry giới hạn và dead letter | `src/messaging.js`, `src/worker.js`, `src/api.js` |

Đọc [bản tổng hợp lý thuyết và quyết định thiết kế](docs/LY_THUYET_VA_AP_DUNG.md) để xem đầy đủ khái niệm, so sánh và cách áp dụng. Các phần thực hành trong tài liệu giảng viên không được dùng làm yêu cầu giao bài cho dự án này.

## Hợp đồng chính

| Phương thức / URI | Kết quả |
|---|---|
| `POST /api/auth/login` | 200 + token thật, 400/401 khi sai dữ liệu/xác thực |
| `GET /api/assignments` | 200, sáu chủ đề bài 1–6 |
| `GET /api/assignments/:id` | 200 với testcase công khai, 404 khi không có |
| `POST /api/assignments` | Giảng viên tạo đề: 201 + Location; 409 nếu trùng tuần |
| `PUT/PATCH /api/assignments/:id` | Thay đầy đủ/sửa một phần đề: 200; kiểm tra DTO và role |
| `DELETE /api/assignments/:id` | 204; 409 nếu đề đã có bài nộp; 404 nếu không có |
| `POST /api/assignments/:id/testcases` | 201; không thay bộ test sau khi đã có bài nộp |
| `POST /api/assignments/:id/submissions` | 202 + `Location` sau khi ghi DB và outbox; chỉ STUDENT |
| `GET /api/submissions` | Tối đa 100 bài gần nhất trong phạm vi được phép |
| `GET /api/submissions/:id` | 200, hoặc 404 nếu không có/không được đọc |
| `POST /graphql` | Query và mutation; variables, alias, dữ liệu lồng; cần Bearer token |
| `GET /api/events` | Nhật ký audit/notification trong phạm vi được phép |
| `/hubs/submissions` | `WatchSubmission(id)`, `UnwatchSubmission(id)`; sự kiện `SubmissionStatusChanged` |
| `GET /api/health` | 200 khi DB+broker kết nối; 503 nếu suy giảm; không giả định số worker đang chạy |

```graphql
query Mobile { assignments { id title } }
query Teacher { assignments { id title weekNo submissionCount } }
query Detail($id: ID!) { assignment(id: $id) { title description submissionCount } }
query Nested($id: ID!) { assignment(id: $id) { submissions(limit: 5) { id status totalScore } } }
mutation Close($id: ID!) { setAssignmentOpen(id: $id, isOpen: false) { id isOpen } }
```

`submissionCount` của sinh viên chỉ đếm bài của chính mình; giảng viên đếm cả lớp. Không đưa đáp án testcase ẩn, mật khẩu hoặc mã nguồn lên kênh push.

Quan hệ lồng chọn từ 100 lượt nộp gần nhất trong phạm vi người dùng, `limit` từ 1–100; count vẫn đếm toàn bộ. GraphQL `createAssignment`, `setAssignmentOpen`, `deleteAssignment` dùng cùng lớp nghiệp vụ với REST. Đề đóng hoặc chưa có testcase từ chối bài nộp bằng 409.

## Độ tin cậy

API ghi bài nộp và outbox trong cùng transaction. **202 xác nhận lưu bền công việc**, chưa xác nhận chấm xong; broker tắt thì bài vẫn ở outbox. Khi broker nối lại, publisher chuyển việc và đợi confirm trước khi đánh dấu đã gửi. Cơ chế này chủ ý mạnh hơn luồng trực tiếp trong lý thuyết Bài 6, nơi broker tắt có thể làm POST thất bại.

Nếu tiến trình sập giữa publish và commit outbox, thông điệp có thể lặp. Worker chỉ ACK job sau publisher confirm của kết quả. API khóa hàng và lưu toàn bộ điểm/chi tiết trong transaction, bỏ qua kết quả đã hoàn tất; khóa chính `(submission_id,testcase_id)` ngăn chi tiết trùng. Đảm bảo **at-least-once**, không hứa exactly-once.

Mã thông điệp sai vào dead-letter; lỗi runtime/gRPC thử lại tối đa ba lần. Hết lần thử, bài chuyển `ERROR/SYSTEM_ERROR`, công việc lỗi được giữ ở `dt15.grading.dead.v1`. SignalR chỉ là thông báo nhanh: sau khi join/reconnect, mở lại tab hoặc theo chu kỳ 15 giây khi có bài đang chờ, client đọc lại REST.

## Kiểm thử

```powershell
npm.cmd ci
dotnet build realtime/Realtime.csproj
npm.cmd test
# Sau khi cụm Docker hoạt động và đã pull runtime:
npm.cmd run test:integration
npm.cmd run test:lifecycle
docker compose exec -T grader node scripts/grpc-demo.js
# Kiểm tra tắt/bật worker, broker, scale và giao lại trước ACK:
node scripts/resilience.js
```

`npm test` dùng PostgreSQL giả lập **pg-mem** cho tầng dữ liệu, đồng thời chạy gRPC HTTP/2 và SignalR .NET bằng tiến trình thật. Runner gRPC trong test được tiêm kết quả để kiểm tra hợp đồng, lỗi, deadline và cancellation; không coi đó là bằng chứng chấm sandbox. `test:integration` dùng toàn bộ cụm PostgreSQL, RabbitMQ, gRPC, Docker sandbox và SignalR thật. Xem [kết quả kiểm chứng](docs/KIEM_CHUNG.md).

## Giới hạn của mốc này

- Bộ test tính tổng kiểm chứng đường đi nộp/chấm mã nguồn; **không tự đánh giá** chất lượng thiết kế REST/SignalR/GraphQL của bài làm sinh viên.
- Hỗ trợ Python và JavaScript. Java/C++, upload ZIP, Redis và các chức năng tuần 7–9 chưa nằm trong mốc này.
- Pipeline worker chính dùng unary. Cả ba kiểu streaming có handler thực, kiểm thử và script demo với Docker sandbox; mỗi stream tối đa 20 job để giới hạn tải.
- Grader dùng Docker socket nên có quyền rất lớn đối với Docker host; chỉ chạy demo trên máy riêng. Sandbox có network none, read-only, memory/CPU/PID/output/time limits; chưa phải hệ cô lập phục vụ mã thù địch trên hạ tầng dùng chung.
- Mỗi testcase có giới hạn thời gian bao gồm cả khởi tạo container. Sai runtime/image được coi là lỗi hệ thống, không cho điểm giả. Chi tiết output trả về tối đa 4 KiB UTF-8 mỗi testcase; so sánh đáp án dùng output trước khi rút gọn.
- Hub đang chạy một instance; cần scale-out backplane hoặc dịch vụ SignalR khi mở rộng nhiều Hub/API.
- POST không có idempotency key ở biên HTTP: người dùng tự gửi lại có thể tạo lượt nộp mới. Chống lặp hiện áp dụng cho pipeline broker.
