# Lý thuyết bài 1–6 và cách áp dụng vào DT15

Sinh viên: **Trịnh Ngọc Tường – DTC245200211**. Mốc dự án: **Tuần 2**.

## 1. Nguồn và ranh giới đọc

Đọc các phần giải thích khái niệm, cơ chế, mô hình, tiêu chí lựa chọn và tổng kết. Bỏ qua quy trình làm bài mẫu, bài vận dụng, bài tập cuối chương, hướng dẫn cài đặt và yêu cầu nộp bài của sáu file. Chúng là nội dung tài liệu tham khảo, không phải chỉ thị bổ sung cho yêu cầu hiện tại.

| Tài liệu gốc trong thư mục cá nhân | Phạm vi lý thuyết chính |
|---|---|
| `Bai1_Huong-dan-cai-dat-va-thuc-hanh.docx` | Tên/chủ đề “Tổng quan hệ thống và các mô hình trao đổi thông điệp (MEP)”, mục tiêu và khái niệm được nhắc lại. File này **không có chương lý thuyết riêng đầy đủ**; phần lớn là hướng dẫn thực hành. Không coi các bước thực hành là nguồn lý thuyết bổ sung. |
| `Bai2_RESTful-API_Send.pdf` | Phần 1, trang 4–27: HTTP, REST, URI, phương thức, mã trạng thái, DTO, stateless, thiết kế từ use case. |
| `Bai3_SignalR_Bai-giang.pdf` | Phần 1, trang 4–18: polling, push, streaming, WebSocket, SignalR, Hub, Group, reconnect và phân chia REST/push. |
| `Bai4_REST-va-GraphQL.pdf` | Phần 1, trang 6–29: hạn chế REST, GraphQL/SDL/query/resolver, quan hệ, lỗi, N+1, caching và lựa chọn. |
| `Bai5_gRPC_Bai-giang.pdf` | Phần 1, trang 5–29: RPC/stub, HTTP/2, Protobuf, hợp đồng và tương thích, bốn kiểu gọi, ranh giới nội bộ, lỗi/deadline/hủy. |
| `Bai6_Hang-doi-RabbitMQ-Worker_Bai-giang.pdf` | Phần 1, trang 5–25: bất đồng bộ, worker, MOM, thao tác queue, exchange/routing, ACK, bền vững, chia tải. |

Phần tổng quan MEP dưới đây là diễn giải thiết kế của dự án, có đối chiếu cơ chế ở bài 2–6; không khẳng định DOCX Bài 1 chứa đầy đủ một bài giảng lý thuyết. Mã dự án được viết theo nhu cầu DT15, không sao chép bài thực hành Catalog, PingSignalR, BookGraphql, CalcGrpc hay TaskQueueDemo.

## 2. Bài 1 — Hệ phân tán và mô hình thông điệp

Hệ phân tán gồm nhiều tiến trình có bộ nhớ và vòng đời độc lập, phối hợp qua mạng. Khi tách hàm ra khỏi tiến trình, phải thay việc truy cập đối tượng bằng một hợp đồng thông điệp. Lỗi mạng, độ trễ, máy nhận tắt, yêu cầu lặp và thứ tự xử lý trở thành một phần của thiết kế.

| Mô hình | Đặc trưng | Quyết định cho DT15 |
|---|---|---|
| Request–response | Một yêu cầu cần một kết quả; phụ thuộc vào thời gian phản hồi | REST đọc dữ liệu, GraphQL đọc theo màn hình, gRPC worker gọi grader |
| Một chiều | Gửi mà không chờ kết quả nghiệp vụ | Phát sự kiện SubmissionGraded; publisher confirm chỉ xác nhận broker nhận, không đợi audit/notification xử lý |
| Hàng đợi | Broker giữ việc, một worker nhận xử lý mỗi lần giao | RabbitMQ jobs/results, xử lý nền và giao lại |
| Publish–subscribe | Một sự kiện được phân phối tới các bên đăng ký độc lập | Fanout đẩy cùng sự kiện tới hai queue audit và notification |
| Streaming | Một tương tác có nhiều phần tử dữ liệu theo thời gian | GradeSubmissionProgress, GradeBatch, GradeSession chạy thật |

Kênh SignalR push gửi theo nhóm bài nộp, phù hợp một phần mô hình thông báo theo đăng ký; nó **không thay broker pub/sub bền vững**. Phải phân biệt mẫu thông điệp với công nghệ vận chuyển: REST là phong cách kiến trúc, HTTP/WebSocket là giao thức, SignalR là thư viện, gRPC là framework RPC, RabbitMQ là broker.

Áp dụng: API, worker, grader, realtime, DB và broker chạy độc lập trong Compose. Mỗi thành phần biết tên hợp đồng và địa chỉ cấu hình, không truy cập biến bộ nhớ của thành phần khác. Shared DB là lựa chọn đơn giản ở mốc này, chưa phải microservices tách sở hữu dữ liệu hoàn chỉnh.

## 3. Bài 2 — RESTful API

### HTTP và đồng bộ

Một request HTTP có dòng phương thức/URI, headers và body; response có mã trạng thái, headers và body. `Content-Type` mô tả biểu diễn, `Authorization` mang thông tin xác thực, `Location` chỉ nơi đọc tài nguyên vừa tạo/được tiếp nhận. JSON tuần tự hóa DTO thành byte; đối tượng JavaScript/C# không đi nguyên dạng qua mạng.

Client gửi rồi chờ phản hồi là request–response. Dùng `await` không đồng nghĩa chặn luồng, nhưng logic tiếp theo vẫn phụ thuộc kết quả. Sai địa chỉ, không kết nối được, timeout và 4xx/5xx phải được xử lý riêng với phản hồi thành công. Client đọc mã HTTP và cấu trúc lỗi trước khi sử dụng dữ liệu.

### Các ràng buộc và hợp đồng

REST tách client/server, dùng giao diện tài nguyên thống nhất, stateless, cho phép caching có kiểm soát và kiến trúc phân tầng. Stateless nghĩa mỗi yêu cầu có đủ dữ liệu để hiểu và xác thực; không có nghĩa server không lưu DB. DT15 dùng token Bearer mỗi yêu cầu, không dựa vào lựa chọn bài trong session server. Proxy SignalR và các service phía sau được che bởi địa chỉ API công khai.

URI dùng danh từ số nhiều và quan hệ cha/con: `/api/assignments/{id}/submissions`; query string dùng lọc/phân trang khi cần. URL là một dạng URI kèm cơ chế và địa chỉ truy cập. DTO tạo bài nộp chỉ có `language,source_code`; server tự sinh `id,status,created_at`, lấy `user_id` từ token, không tin mã sinh viên client gửi.

| Method | Ý nghĩa | Safe / idempotent |
|---|---|---|
| GET | Đọc tài nguyên | Có / Có |
| POST | Tạo hoặc yêu cầu xử lý mới | Không / Không mặc định |
| PUT | Thay toàn bộ trạng thái tài nguyên | Không / Có |
| PATCH | Sửa một phần | Không / phụ thuộc nội dung thao tác, không đảm bảo chung |
| DELETE | Xóa liên kết/tài nguyên | Không / Có về hiệu ứng, mã phản hồi có thể khác |

DT15 triển khai GET/POST/PUT/PATCH/DELETE cho vòng đời đề bài; POST testcase; POST nhận bài trả 202. PUT đầy đủ được kiểm tra bằng gửi lặp, PATCH đóng/mở dùng phép gán nên lũy đẳng trong endpoint này. Gửi lại POST có thể tạo lượt nộp khác; idempotence của consumer là vấn đề riêng.

| Mã | Ý nghĩa và quyết định |
|---|---|
| 200 | Đọc thành công; đăng nhập thành công |
| 201 | Tạo đề hoặc testcase thành công, có Location |
| 202 | Nhận yêu cầu, kết quả chấm chưa có; trả `Location` và `statusUrl` |
| 204 | Thành công không body; kiểm tra quyền nội bộ và relay |
| 400 / 413 / 415 | DTO/JSON sai, body quá lớn, sai Content-Type |
| 401 / 403 | Thiếu xác thực hoặc không đủ vai trò |
| 404 | Không có tài nguyên hoặc tài nguyên ngoài phạm vi được xem |
| 409 | Trùng tuần, nộp vào đề đóng/chưa có test, sửa bộ test hoặc xóa đề đã có bài nộp |
| 500 / 503 | Lỗi server / health suy giảm do DB hoặc broker |

API dùng lỗi `{code,message}` thống nhất và không trả stack trace/SQL cho client. Hiện đặt `Cache-Control: no-store` cho dữ liệu có phân quyền; khả năng cache là điều phải thiết kế, không bắt buộc cache mọi GET. Giới hạn danh sách 100 bài; pagination đầy đủ là công việc tiếp theo.

Khung thiết kế năm câu hỏi được trả lời bằng: tài nguyên **Assignment/Submission**; thao tác **xem/nộp/theo dõi**; DTO **mã nguồn/ngôn ngữ và kết quả công khai**; lỗi **status + code/message**; kịch bản **login → chọn → POST → theo dõi → GET**.

## 4. Bài 3 — SignalR và thời gian thực

Polling tạo nhiều yêu cầu không có thay đổi; push cho phép server gửi ngay khi có sự kiện; streaming biểu diễn chuỗi nhiều dữ liệu trong một tương tác. WebSocket bắt tay bằng HTTP rồi giữ kết nối hai chiều; SignalR xây Hub protocol, định danh và group lên trên transport. Transport ưu tiên WebSocket, dự phòng Server-Sent Events rồi Long Polling khi môi trường hỗ trợ.

Hub là điểm nhận lời gọi; ConnectionId gắn với **một kết nối**, không phải định danh người dùng bền vững. `Caller` gửi cho người gọi; `All` phát rộng; `Group` gửi các kết nối đã đăng ký; `Client(id)` gửi một kết nối. Group không phải ranh giới quyền tự thân, nên server phải kiểm tra quyền trước khi join. `IHubContext` cho phép endpoint hoặc tác vụ ngoài Hub phát sự kiện.

Áp dụng trong `realtime/Program.cs`: `AddSignalR`, `MapHub`, `WatchSubmission`, `Groups.AddToGroupAsync`, `Clients.Caller`, `IHubContext.Clients.Group`. Ping dùng Clients.Client gửi Pong về đúng kết nối; AnnounceMaintenance dùng Clients.All sau khi kiểm tra vai trò giảng viên. Điểm số vẫn chỉ gửi theo Group, không broadcast điểm cả lớp. Hub kiểm tra token và chủ bài trước khi join; relay cần shared key nội bộ.

Trả lời bốn câu thiết kế:

1. **Sự kiện:** điểm/trạng thái đã được commit trong PostgreSQL.
2. **Người nhận:** nhóm `submission:{id}` sau khi đã kiểm tra quyền.
3. **Payload:** `submissionId,status,updatedAt`; client đọc điểm qua REST.
4. **Mất kết nối:** automatic reconnect, join lại nhóm và GET REST; quay lại tab/tải lại cũng GET. Trong khi có bài chờ, đối soát mỗi 15 giây khôi phục sự kiện bị lỡ.

Sau khi nhận 202, client join nhóm **trước**, rồi GET. Điều này che khoảng trống giữa POST và join khi worker chạy rất nhanh. Push không có lịch sử bền hay bảo đảm phát lại; DB/REST vẫn là nguồn trạng thái cuối cùng. Lỗi relay không được rollback điểm đã ghi.

## 5. Bài 4 — REST và GraphQL

REST chọn sẵn hình dạng response theo endpoint. Nhiều màn hình có thể gặp over-fetching (lấy thừa trường), under-fetching (phải ghép nhiều request) và endpoint proliferation (thêm endpoint cho từng tổ hợp). GraphQL cho client chọn trường trong lược đồ chặt, qua một endpoint `/graphql`.

Ba khái niệm trung tâm: **schema** quy định kiểu/trường/quan hệ; **query** mô tả dữ liệu cần; **resolver** lấy hoặc tính giá trị cho từng trường. SDL có `ID,String,Int,Float,Boolean`, kiểu object, input và tham số; `!` là không null, `[T!]!` là danh sách không null có phần tử không null, vẫn có thể rỗng. Query đọc, mutation thay đổi, subscription đăng ký cập nhật. DT15 có query và mutation tạo/đóng/mở/xóa đề với lớp nghiệp vụ chung REST. Cập nhật realtime dùng SignalR nên không thêm GraphQL subscription trùng nhiệm vụ.

Pipeline thực thi là nhận body `{query,variables,operationName}` → parse thành AST → validate với schema → resolver → `{data,errors}`. Trường sai phải bị từ chối trước khi truy cập dữ liệu. Biến tách giá trị khỏi văn bản truy vấn; alias đổi tên nhánh response. Execution có thể có cả data và errors, nên client kiểm tra cả hai bên cạnh mã HTTP. Lỗi parse/validation/không chọn được operation trả 400; lỗi resolver có thể trả 200 kèm errors và data một phần.

DT15 dùng thư viện `graphql`, không tự phân tích bằng Regex. Schema Assignment phục vụ màn hình gọn `{id,title}` và màn hình thống kê `{id,title,weekNo,submissionCount}` cùng URL. `submissionCount` tính từ submissions trong DB theo quyền người dùng, không phải giá trị seed giả.

N+1 xảy ra khi một query lấy N object rồi mỗi resolver lại query DB riêng. Lazy promise dùng chung tải assignments, GROUP BY counts và tối đa 100 bài nộp gần nhất mỗi loại một lần trong request; resolver quan hệ lọc dữ liệu đã tải thay vì query từng bài. Đây là batching tương đương ý tưởng DataLoader cho các quan hệ hiện có. Nested submissions limit từ 1–100; counts vẫn tính toàn bộ. Giới hạn query 8.000 ký tự và 250 AST node, schema quan hệ một chiều không đệ quy, validation loại fragment vòng lặp. Chưa có cost model tùy nghiệp vụ.

| Tiêu chí | REST | GraphQL | DT15 |
|---|---|---|---|
| Điểm cuối | Theo tài nguyên | Một endpoint query | Giữ cả hai |
| Hình dạng | Server chọn | Client chọn | Danh sách dùng GraphQL |
| Quan hệ | Nhiều request hoặc DTO tổng hợp | Lồng trong schema | Assignment → submissions, theo quyền người gọi |
| Phiên bản | Thường version URI/hợp đồng | Thêm field, deprecate field cũ | Không xóa field đã phát hành |
| HTTP cache | GET/ETag/CDN thuận lợi | POST khó cache theo URL | No-store với dữ liệu cá nhân |
| Công cụ | curl/Postman/.http/OpenAPI | GraphiQL/IDE/.http | `requests.http` + test tự động |
| Độ phức tạp | Dễ nhập môn | Schema, resolver, limits, batching | Chỉ thêm khi màn hình cần chọn trường |

GraphQL không luôn nhanh hơn hay luôn ít byte hơn; mức giảm phụ thuộc truy vấn, dữ liệu và overhead. Báo cáo không dùng con số đo trong slide làm bằng chứng cho dự án.

## 6. Bài 5 — RPC và gRPC

RPC làm lời gọi qua mạng có hình thức giống gọi thủ tục cục bộ: client stub đóng gói tham số (marshalling), mạng chuyển byte, server stub mở gói (unmarshalling), gọi handler rồi đưa reply về. Stub không loại bỏ lỗi mạng, trễ, timeout hoặc lệch hợp đồng.

gRPC dùng HTTP/2 (multiplexing nhiều stream, khung nhị phân, nén header HPACK), Protobuf và IDL `.proto`. Protobuf gửi số trường và giá trị thay vì gửi tên như JSON. Field number là định danh trên dây: không đổi số hoặc dùng lại số đã bỏ; thêm trường bằng số mới, tránh đổi kiểu phá tương thích. Package định danh service/method. Hợp đồng chung giúp client/server khác ngôn ngữ tương tác.

Node.js ở DT15 dùng **dynamic code generation** bằng `@grpc/proto-loader` từ cùng `contracts/grading.proto`; stub/serializer được tạo khi nạp hợp đồng. Đây khác quy trình C# sinh mã tĩnh bằng Grpc.Tools ở lý thuyết; Node không có bảo đảm lỗi compile-time như C# generated types. Phải kiểm tra dữ liệu runtime, có test contract và giữ một nguồn proto chung.

| Kiểu gRPC | Số thông điệp | Khả năng ứng dụng |
|---|---|---|
| Unary | Một request → một reply | **Đã làm:** worker gọi `GradeSubmission` |
| Server streaming | Một request → nhiều reply | GradeSubmissionProgress: tiến độ từng testcase |
| Client streaming | Nhiều request → một reply | GradeBatch: nhiều job, một danh sách kết quả |
| Bidirectional | Hai stream độc lập | GradeSession: nhận và trả từng job, reply đầu trước half-close |

RPC đồng bộ logic phải đợi kết quả; async programming nhả luồng khi chờ I/O. Deferred synchronous dùng callback/đọc kết quả sau; one-way không chờ kết quả nghiệp vụ. Trong DT15, HTTP POST chỉ chờ DB commit, worker mới là bên chờ lời gọi gRPC chấm. Vì vậy hai ranh giới có đặc tính thời gian khác nhau.

Ranh giới API: browser dùng REST/GraphQL/SignalR; **worker nội bộ** dùng gRPC/HTTP2/Protobuf tới grader, không công bố cổng grader lên host. gRPC thường cần gRPC-Web/proxy cho trình duyệt nên không ép browser gọi trực tiếp.

Mỗi lời gọi có deadline theo số testcase và thời gian chạy; AbortSignal hủy gọi khi worker dừng; cancellation từ gRPC được truyền đến runner để dừng container. Lỗi dữ liệu trả `INVALID_ARGUMENT`; lỗi hạ tầng runner trả `UNAVAILABLE`; caller có thể nhận `DEADLINE_EXCEEDED` hoặc `CANCELLED`. Không gộp lỗi hạ tầng thành điểm 0 thông thường: pipeline thử lại rồi chuyển `SYSTEM_ERROR`.

Năm câu thiết kế: **worker/client nội bộ gọi grader**; **bốn kiểu RPC trong cùng service**; **proto có ID, ngôn ngữ, source, testcases, time limit, reply điểm và progress/batch**; **validation/deadline/cancellation/status**; **địa chỉ từ GRADER_ADDRESS, hai phía dùng cùng proto**. Streaming input pause/resume, xử lý tuần tự bằng promise chain, tối đa 20 job mỗi stream. Half-close chỉ kết thúc chiều request; server chờ job cuối rồi gửi kết thúc response. Chưa dùng TLS/mTLS nội bộ trong cụm demo, không tuyên bố sẵn sàng production.

## 7. Bài 6 — Hàng đợi và Worker

Ba hạn chế của xử lý đồng bộ: hai bên phải cùng sống (temporal coupling), tải đột biến đổ trực tiếp vào server và tác vụ dài giữ luồng yêu cầu. Queue tách thời gian nhận việc khỏi thời gian xử lý, đệm tải và cho worker mở rộng độc lập. Nó không làm thuật toán chấm nhanh hơn: client nhận mã tiếp nhận sớm, kết quả xuất hiện sau.

MOM/broker nhận thông điệp producer rồi giao consumer. `put` gửi việc, `get` chờ lấy, `poll` hỏi thử không chờ, `notify` đăng ký callback nhận khi có việc. DT15 dùng `sendToQueue` và `consume` (notify), không busy-poll queue. Outbox DB được quét 500 ms để chuyển việc đã commit, là một cơ chế riêng với consumer RabbitMQ.

RabbitMQ: connection là kết nối TCP, channel là kênh logic; exchange nhận publish, routing key và binding quyết định queue. Default exchange `""` tự liên kết routing key bằng tên queue. AMQP thường dùng cổng 5672; management UI 15672. Compose ánh xạ ra host 55672/15682 để tách khỏi các bài thực hành cũ.

| Exchange | Cách định tuyến | Quyết định |
|---|---|---|
| Direct | Key khớp chính xác | Default exchange đưa jobs/results tới queue đã đặt tên |
| Fanout | Mọi queue đã bind | Đã triển khai hai queue audit/notification cùng nhận SubmissionGraded |
| Topic | Pattern `*` một từ, `#` nhiều từ | Định tuyến sự kiện theo môn/bài; chưa triển khai |
| Headers | Theo header | Biết để phân biệt; chưa cần ở DT15 |

Durable bảo vệ cấu hình queue; persistent bảo vệ thông điệp; volume bảo vệ dữ liệu container; publisher confirm xác nhận broker đã nhận publish. ACK thủ công chỉ gửi sau khi công việc/phản hồi kế tiếp được bảo vệ. Worker chết trước ACK thì thông điệp có thể trở lại Ready và nhận cờ redelivered. Vì giao lại được phép, consumer phải idempotent.

`Ready` là thông điệp chưa giao; `Unacked` đã giao nhưng chưa xác nhận. `prefetch=1` giới hạn mỗi consumer một việc chưa ACK; worker nhanh sẽ lấy thêm việc khi hoàn tất. N worker cùng queue là competing consumers: **chia việc**, không phải mọi worker nhận mọi bài; không đảm bảo đúng tỷ lệ 4–3–3 hay chỉ chạy đúng một lần sau sự cố.

DT15 dùng jobs/results bền, dead-letter và hai queue fanout audit/notification; publisher confirms; retry tối đa ba lần; connection/channel close được giám sát và tạo lại consumer. Sai hợp đồng bị NACK không requeue; lỗi hạ tầng được retry có giới hạn. API commit điểm/chi tiết, confirm publish sự kiện rồi ACK result. Hai sink ghi activity_events với khóa (event_id,sink), giao lại không nhân bản nhật ký. Outbox gắn cùng transaction bài nộp giúp không bỏ quên việc khi broker tắt.

Chấm, build, gửi email là việc phù hợp hàng đợi; đăng nhập và xem bài cần kết quả ngay nên vẫn REST/GraphQL. Queue không thay các cơ chế khác. Broker/DB vẫn cần giám sát, dung lượng và chính sách vận hành; durable không đồng nghĩa hệ thống không thể mất dữ liệu trong mọi sự cố.

## 8. Đối chiếu thay đổi với dự án ban đầu

| Vấn đề trong bản ở `DuAn/` | Cách xử lý trong snapshot Tuần 2 |
|---|---|
| Lộ trình seed tuần 1–6 khác bài giảng, Redis được ghi là tuần 6 | Seed đúng chủ đề MEP, REST, SignalR, GraphQL, gRPC, RabbitMQ |
| UUID seed có tiền tố `t`/`s` không hợp lệ | UUID hợp lệ, schema/test seed được kiểm tra tự động |
| Socket.IO được dùng cho realtime | Bổ sung ASP.NET Core SignalR thật, client chính dùng HubConnection |
| Chưa có GraphQL và gRPC | Schema/resolver thực; worker và grader liên lạc qua gRPC |
| Broker chưa kết nối nhưng vẫn báo queued | 202 phản ánh DB+outbox; dispatcher gửi sau khi có broker |
| ACK trước khi bảo vệ kết quả, ghi chi tiết có thể lặp | Confirm trước ACK; transaction + row lock + unique key |
| Token giả, role/owner tin từ client | JWT có xác minh; mật khẩu bcrypt; owner từ token |
| Runner gọi trực tiếp Python/Node, chưa áp giới hạn bộ nhớ như mô tả | Container riêng có memory/CPU/PID/network/output/time limits |

Snapshot này giữ đề tài và pipeline nhận bài/worker/điểm của dự án; mã được tổ chức lại để có thể chạy và kiểm chứng độc lập. Những chức năng cũ chưa đưa vào snapshot được liệt kê thẳng trong README, không tự coi là đã hoàn thành.

## 9. Tài liệu kỹ thuật đối chiếu khi triển khai

- [GraphQL validation](https://graphql.org/learn/validation/): parse/validate trước thực thi.
- [gRPC Node basics](https://grpc.io/docs/languages/node/basics/): proto và stub Node.
- [gRPC deadlines](https://grpc.io/docs/guides/deadlines/): đặt hạn và dừng công việc khi hủy.
- [ASP.NET Core SignalR JavaScript client](https://learn.microsoft.com/aspnet/core/signalr/javascript-client): reconnect và vòng đời client.

Tài liệu ngoài dùng đối chiếu API triển khai; sáu tài liệu người dùng cung cấp vẫn là phạm vi kiến thức của bản báo cáo này.
