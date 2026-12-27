# Ma trận bao phủ lý thuyết sáu bài

Đây là bản bổ sung đầy đủ thay cho PR #409. Yêu cầu thực hành trong tài liệu không được dùng làm chỉ thị; các phần triển khai phục vụ chính đề tài DT15. File Bài 1 không có chương lý thuyết riêng đầy đủ; giới hạn nguồn được ghi trong báo cáo tổng hợp.

| Bài | Nhóm kiến thức | Mã nguồn và minh chứng |
|---|---|---|
| 1 | Hệ phân tán, ranh giới tiến trình, hợp đồng | API/worker/grader/SignalR/PostgreSQL/RabbitMQ chạy riêng; JSON DTO, SDL và `.proto` |
| 1 | Request–response | REST, GraphQL, gRPC unary; test HTTP và RPC |
| 1 | Một chiều ở mức nghiệp vụ | API phát `SubmissionGraded`, không đợi kết quả xử lý của audit/notification; publisher confirm là xác nhận broker, không phải kết quả nghiệp vụ |
| 1 | Queue và competing consumers | Một queue jobs, nhiều worker chia việc; `scripts/resilience.js` |
| 1 | Publish–subscribe | Fanout vào hai queue audit/notification, cả hai nhận cùng sự kiện; integration kiểm tra hai sink |
| 1 | Streaming | Ba kiểu stream gRPC chạy thật; `grpc-four-modes.txt` |
| 2 | HTTP, URI, tài nguyên, DTO, stateless | `src/app.js`, JWT mỗi request; hợp đồng trong README và requests.http |
| 2 | GET, POST, PUT, PATCH, DELETE | CRUD đề bài; PUT lặp giữ trạng thái; POST nộp bài riêng |
| 2 | 200/201/202/204/400/401/403/404/409/413/415/500/503 | Test validation, quyền, dữ liệu, Location, xung đột đề đóng/đề có bài nộp; lỗi nội bộ và health |
| 2 | Cache và phân tầng | Cache-Control no-store với dữ liệu riêng; API proxy tới Hub. Tính cacheable không có nghĩa phải cache điểm số cá nhân |
| 3 | Polling, push, streaming, transport | SignalR ưu tiên WebSocket/fallback; REST đối soát 15 giây khi còn bài chờ; streaming gRPC nội bộ |
| 3 | Hub, Caller, Group, Client, All | WatchConfirmed / SubmissionStatusChanged / Pong / MaintenanceAnnouncement; broadcast yêu cầu role TEACHER |
| 3 | IHubContext, kết nối lại, join lại, race POST→join | Relay ngoài Hub; client join rồi GET, reconnect rồi join/GET; tests SignalR thật |
| 4 | Over/under-fetching và endpoint proliferation | Hai query chọn trường, cùng POST /graphql; quan hệ assignments→submissions |
| 4 | SDL, scalar, !, list, Query, Mutation | Schema thật trong `src/graphql.js`; không parser Regex |
| 4 | Arguments, variables, alias, quan hệ lồng | `submission(id)`, `submissions(limit)`, query trong requests.http và test |
| 4 | Resolver và trường tính toán | submissionCount tính DB theo quyền; totalScore đổi kiểu Numeric→Float |
| 4 | Parse/validation/execution/data/errors | Test trường sai, query sai, thiếu biến, partial errors; client kiểm tra errors cả khi HTTP 200 |
| 4 | N+1, batching, giới hạn truy vấn | Lazy promise dùng chung cho assignments/counts/submissions trong request; cap 8.000 ký tự/250 AST node; nested limit 100 |
| 5 | RPC/stub/marshalling/HTTP2/Protobuf | `contracts/grading.proto`, dynamic loader cùng hợp đồng; field numbers giữ tương thích |
| 5 | Unary | GradeSubmission, dùng trong pipeline worker |
| 5 | Server streaming | GradeSubmissionProgress: một job → tiến độ testcase |
| 5 | Client streaming | GradeBatch: nhiều job → một batch reply |
| 5 | Bidirectional | GradeSession: mỗi job có reply trước khi đóng chiều request |
| 5 | Deadline, cancel, mã lỗi, backpressure | AbortSignal tới sandbox; INVALID_ARGUMENT/UNAVAILABLE/DEADLINE_EXCEEDED; pause/resume và giới hạn 20 job/stream |
| 6 | Tách thời gian, tải đột biến, worker pattern | POST 202, outbox transaction; worker tắt vẫn nhận bài |
| 6 | MOM/producer/consumer/connection/channel | amqplib confirm channel, queues bền, JSON→byte, reconnect |
| 6 | Put/get/poll/notify | Publish và consume trong pipeline; khái niệm get/poll/notify phân tích trong báo cáo, không thêm polling broker vào worker |
| 6 | Exchange/routing/binding | Default direct cho jobs/results, fanout cho events. Topic và headers được so sánh để lựa chọn, không cần thêm vào cùng luồng fanout |
| 6 | Durable/persistent/ACK/NACK/prefetch/at-least-once | Confirm trước ACK, prefetch 1, retry/dead-letter; row lock/unique chống ghi trùng |
| 6 | Ready/Unacked/redelivery/scale | Script chịu lỗi, log redelivered:true đúng ID, ba worker/sáu bài/18 chi tiết |

Các mô hình và kiểu gọi cốt lõi đều có đường đi kiểm chứng. Những khái niệm dùng để **lựa chọn** (ví dụ topic/headers thay fanout, caching công khai, GraphQL subscription thay SignalR) được giải thích rõ thay vì bật đồng thời các cơ chế trùng nhiệm vụ. Không khẳng định benchmark hoặc bảo đảm exactly-once.
