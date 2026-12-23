# Báo cáo Thực hành Bài 5: Giao tiếp giữa các dịch vụ với gRPC

**Học phần:** Phát triển ứng dụng phân tán  
**Sinh viên thực hiện:** Phan Quang Tùng  
**Mã sinh viên:** DTC245200250  
**Lớp:** K23.K1.D2.2627.CNTT K23E  

---

## 1. Trả lời ba câu hỏi đầu giờ (Slide 3 & Slide 65)

1. **Hàm chấm bài `Grade(bai)` chuyển sang một máy khác. Có cách nào để chỗ gọi vẫn chỉ viết một dòng "gọi hàm" như cũ không?**
   - **Có**, nhờ cơ chế **RPC (Remote Procedure Call)** hiện thực qua **gRPC**. Công cụ `Grpc.Tools` đọc tệp hợp đồng `.proto` để tự động sinh ra **Client Stub** (`GradingServiceClient`) và **Server Stub** (`GradingServiceBase`). Tại nơi gọi, lập trình viên chỉ viết một dòng `var reply = await gradingClient.GradeSubmissionAsync(req, deadline: ...);` trông như gọi hàm cục bộ — toàn bộ công đoạn đóng gói sang nhị phân Protobuf (*marshalling*), truyền qua HTTP/2 và mở gói (*unmarshalling*) đều do stub đảm nhận. Tuy nhiên, vì đây là lời gọi mạng phân tán nên bắt buộc phải đặt **`deadline`**, truyền **`CancellationToken`** và bắt **`RpcException`**.
2. **Vì sao trình duyệt của sinh viên KHÔNG gọi thẳng dịch vụ chấm bài, mà phải đi qua API nộp bài?**
   - **Về mặt giao thức:** Dịch vụ chấm bài (`Grading.GrpcService` ở cổng `5101`) chỉ giao tiếp bằng **HTTP/2 thuần (không TLS - h2c) + khung nhị phân Protobuf**; trình duyệt thông thường gửi HTTP/1.1 hoặc không thể điều khiển trực tiếp framing/trailers HTTP/2 của gRPC thuần nên nhận ngay lỗi **`400 Bad Request` (`HTTP/2 only endpoint`)**.
   - **Về mặt kiến trúc & bảo mật:** Dịch vụ chấm bài là **API nội bộ (internal)** đặt sau tường lửa, không được phơi bày trực tiếp ra Internet. `Submission.GrpcApi` (cổng `5000`) đóng vai trò **cổng biên (API Gateway)** tiếp nhận REST/JSON thân thiện với mọi trình duyệt/thiết bị di động, kiểm tra dữ liệu đầu vào rồi mới chuyển tiếp sang gRPC ở hậu phương.
3. **Cùng một bài nộp, gửi bằng JSON (REST) và bằng Protobuf (gRPC): bên nào nhỏ hơn, nhỏ hơn khoảng bao nhiêu phần trăm?**
   - **Protobuf nhỏ hơn rõ rệt:** Với cùng bài nộp mẫu (câu trả lời 60 ký tự), phần nội dung yêu cầu ở dạng JSON tốn **134 byte**, trong khi gRPC/Protobuf (74 byte dữ liệu + 5 byte khung gRPC) chỉ tốn **79 byte** — bằng **59%** kích thước JSON (**nhỏ hơn ~41%**). Tính cả cặp yêu cầu + phản hồi thì Protobuf tốn **163 byte** so với **261 byte** của JSON (**62%**). Khi đo thực tế cả header HTTP trên socket qua **100 lần gọi liên tiếp**, tổng byte của gRPC bằng **79,1%** so với REST (`43.875 B` so với `55.484 B`), nhờ Protobuf **không gửi lặp lại tên trường dạng chuỗi** mà chỉ gửi **số thứ tự trường (`field number`)** kèm giá trị nhị phân.

---

## 2. Thiết kế & Giải thích chuyên sâu (Tiêu chí 3 — Slide 50, 58, 59, 63)

### 2.1. Năm câu hỏi thiết kế gRPC cho hệ thống EduSubmit (Slide 50)

1. **Ranh giới (Ai gọi ai? Nội bộ hay bên ngoài? Có chờ kết quả không?):**
   - Máy khách bên ngoài (PowerShell, REST Client, trình duyệt) chỉ giao tiếp với cổng biên `Submission.GrpcApi` (`:5000`) qua **REST/JSON**.
   - Bên trong hệ thống, `Submission.GrpcApi` gọi sang dịch vụ nội bộ `Grading.GrpcService` (`:5101`) bằng **gRPC**. Vì API nộp bài cần lấy điểm và nhận xét ngay để trả về cho sinh viên trong cùng lượt HTTP nên đây là **lời gọi RPC đồng bộ về mặt logic** (sử dụng `async/await` để không khóa luồng xử lý của Web Server).
2. **Thủ tục (Tên `rpc` là động từ gì? Kiểu gọi nào?):**
   - `rpc GradeSubmission (GradeSubmissionRequest) returns (GradeSubmissionReply)` — kiểu **Unary** (1 yêu cầu $\rightarrow$ 1 kết quả chấm).
   - Mở rộng **BT1 (Bắt buộc):** `rpc GetSubmissionHistory (HistoryRequest) returns (HistoryReply)` — kiểu **Unary** trả danh sách `repeated GradeRecord`.
   - Mở rộng **BT2:** `rpc WatchSubmissions (WatchRequest) returns (stream GradeRecord)` — kiểu **Server Streaming** đẩy từng kết quả chấm mới về theo thời gian thực.
3. **Thông điệp (Cấu trúc `message` và số thứ tự trường — `field number`):**
   - `GradeSubmissionRequest`: `submission_id = 1` (`int32`), `assignment_id = 2` (`int32`), `student_id = 3` (`string`), `answer_text = 4` (`string`).
   - `GradeSubmissionReply`: `submission_id = 1` (`int32`), `score = 2` (`int32`), `feedback = 3` (`string`), `grader = 4` (`string`).
   - `GradeRecord` (cho BT1 & BT2): `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `score = 4`, `feedback = 5`, `graded_at = 6`. Các số thứ tự `1..6` là định danh nhị phân cố định trên đường truyền, tuyệt đối không thay đổi sau khi phát hành hợp đồng.
4. **Lỗi và thời gian (Mã lỗi, Deadline, Hủy yêu cầu):**
   - Đặt hạn chót **`deadline: DateTime.UtcNow.AddSeconds(3)`** và truyền **`httpContext.RequestAborted`** cho mọi lời gọi nội bộ từ API nộp bài sang dịch vụ chấm.
   - Nếu dịch vụ chấm tắt (`StatusCode.Unavailable`) hoặc xử lý quá 3 giây (`StatusCode.DeadlineExceeded`), `Submission.GrpcApi` bắt `RpcException` và chủ động trả mã HTTP **`503 Service Unavailable`** (kèm `ProblemDetails` nêu rõ nguyên nhân) thay vì để sập thành lỗi `500`.
   - Với truy vấn thiếu `student_id` ở BT1/BT2, máy chủ gRPC ném `RpcException(StatusCode.InvalidArgument, "Thieu student_id.")`.
5. **Kết nối (Địa chỉ dịch vụ, nơi giữ `.proto`, phân vai Server/Client):**
   - Tệp hợp đồng gốc đặt duy nhất tại `Grading.GrpcService/Protos/grading.proto`.
   - `Submission.GrpcApi` đọc địa chỉ `"GradingUrl": "http://localhost:5101"` từ `appsettings.json`, đăng ký **`GrpcChannel`** và **`GradingServiceClient` dạng `Singleton`** trong Dependency Injection để tái sử dụng một kết nối TCP HTTP/2 đa luồng (*multiplexing*) cho mọi yêu cầu.

---

### 2.2. Vì sao cần tách `GrpcServices="Server"` và `GrpcServices="Client"` trên cùng một tệp `.proto`?

- Trong giải pháp `GrpcSubmissionSystem`, chỉ tồn tại **một tệp hợp đồng duy nhất** (`src/Grading.GrpcService/Protos/grading.proto`), nhưng được tham chiếu theo hai vai trò khác nhau trong `.csproj`:
  - Tại **`Grading.GrpcService.csproj`**: `<Protobuf Include="Protos/grading.proto" GrpcServices="Server" />` chỉ sinh ra các lớp thông điệp và lớp trừu tượng cơ sở **`GradingService.GradingServiceBase`** để dịch vụ chấm kế thừa (`override`). Không sinh mã client dư thừa.
  - Tại **`Submission.GrpcApi.csproj`** và **`Submission.GrpcClient.csproj`**: `<Protobuf Include="../Grading.GrpcService/Protos/grading.proto" GrpcServices="Client" />` chỉ sinh các lớp thông điệp và lớp stub **`GradingService.GradingServiceClient`** để gọi từ xa. Đặc biệt, dù `Submission.GrpcApi` là một dự án Web API (`Microsoft.NET.Sdk.Web`), đối với `Grading.GrpcService` thì nó đóng vai trò là **máy khách gRPC**, nên phải khai báo `GrpcServices="Client"`.
- **Lợi ích cốt lõi:** Giữ nguyên tắc **Single Source of Truth (Một nguồn hợp đồng duy nhất)**. Khi cập nhật `.proto`, cả hai phía cùng biên dịch lại từ một tệp và phát hiện mọi sai lệch kiểu/tên thủ tục ngay ở **thời điểm biên dịch (compile-time)** thay vì lỗi lúc chạy. Toàn bộ mã sinh nằm trong `obj/` nên không đưa lên Git.

---

### 2.3. Phát hiện và khắc phục lỗi thật "thiếu `answerText`" của code giáo trình (Slide 59)

- **Nguyên nhân lỗi:** Trong C#, thuộc tính `string` của lớp message do Protobuf sinh ra không bao giờ chấp nhận giá trị `null` (setter gọi `ProtoPreconditions.CheckNotNull(value)`). Khi máy khách gửi JSON `{"assignmentId": 1, "studentId": "SV001"}` (bỏ qua khóa `answerText`), ASP.NET Core gán `request.AnswerText = null`. Nếu gán thẳng `AnswerText = request.AnswerText` vào `GradeSubmissionRequest`, chương trình sẽ ném `ArgumentNullException` làm API sập với mã **`500 Internal Server Error`**.
- **Cách khắc phục đã áp dụng:** Tại `Submission.GrpcApi/Program.cs`, chuẩn hóa `var answerText = request.AnswerText ?? "";` trước khi khởi tạo `GradeSubmissionRequest` (đồng thời kiểm tra tương tự ở `GradingService.cs`). Nhờ đó, yêu cầu thiếu `answerText` được xử lý an toàn là bài nộp rỗng (`0` ký tự $< 12 \rightarrow$ trả **`200 OK` với `score = 3`**), tuyệt đối không còn lỗi `500`.

---

### 2.4. Bảng số đo JSON vs Protobuf (1 lần & 100 lần) và Giải thích

| Kịch bản đo thực tế | REST / JSON | gRPC / Protobuf | Tỉ lệ `gRPC / REST` | Giải thích nguyên nhân kỹ thuật |
|---|---:|---:|---:|---|
| **1 yêu cầu chấm bài** (câu trả lời 60 ký tự) | **134 B** | **79 B** *(74 B + 5 B khung)* | **59%** | JSON phải truyền chuỗi tên trường (`"submissionId"`, `"assignmentId"`, `"studentId"`, `"answerText"`), dấu ngoặc, dấu hai chấm và số dạng chữ (`"1001"` = 4 byte); Protobuf chỉ gửi tag 1 byte + varint (`1001` = 2 byte `E9 07`) + chuỗi thuần |
| **1 phản hồi kết quả chấm** | **127 B** | **84 B** *(79 B + 5 B khung)* | **66%** | Bỏ hoàn toàn các khóa `"submissionId"`, `"score"`, `"feedback"`, `"grader"` trên đường truyền |
| **Tổng 1 cặp Yêu cầu + Phản hồi** | **261 B** | **163 B** | **62%** | Tiết kiệm **38%** dung lượng phần thân thông điệp |
| **100 lần gọi liên tiếp — Tổng byte thực trên Socket** *(BT3, bọc `NetworkStream`)* | **55.484 B** *(gửi 26.992 B, nhận 28.492 B)* | **43.875 B** *(gửi 32.307 B, nhận 11.568 B)* | **79,1%** | Khi tính cả khung giao thức trên TCP socket, khoảng cách thu hẹp từ 62% lên **79,1%** do gRPC gửi kèm khung điều khiển HTTP/2 (`SETTINGS`, `WINDOW_UPDATE`, pseudo-headers, `grpc-accept-encoding`) ở chiều gửi; bù lại chiều nhận của gRPC cực kỳ nhỏ gọn (**11.568 B** so với **28.492 B** của REST nhờ nén header HPACK + Protobuf) |
| **100 lần gọi tuần tự — Thời gian trên cùng máy (`localhost`)** | **112,2 ms** | **85,8 ms** | **~76%** | Trên cùng máy (`loopback`), độ trễ mạng $\approx 0$ và gói tin nhỏ nên chênh lệch chỉ vài chục mili-giây. Lợi thế tốc độ của gRPC bộc lộ mạnh nhất khi đi qua **mạng thật**, **gọi song song đa luồng trên 1 kết nối HTTP/2**, thông điệp lớn hoặc **streaming** |

---

### 2.5. Phân biệt API hướng máy khách (Biên ngoài) và API nội bộ (Bên trong)

| Tiêu chí | API hướng máy khách (`Submission.GrpcApi :5000`) | API nội bộ (`Grading.GrpcService :5101`) |
|---|---|---|
| **Đối tượng gọi** | Trình duyệt web, ứng dụng di động, bên thứ ba, REST Client | Các microservice nội bộ đứng sau tường lửa |
| **Công nghệ & Giao thức** | REST / GraphQL trên HTTP/1.1 hoặc HTTP/2 | gRPC trên **HTTP/2** bắt buộc (hoặc hàng đợi AMQP ở Bài 6) |
| **Định dạng & Hợp đồng** | Văn bản **JSON** dễ đọc, dễ gỡ lỗi; OpenAPI / GraphQL SDL | Nhị phân **Protobuf** nhỏ gọn; hợp đồng chặt **`.proto`** |
| **Kiểm tra kiểu & Tương thích** | Kiểm tra lúc chạy (runtime); ưu tiên tương thích ngược rộng rãi | Kiểm tra ngay **lúc biên dịch** nhờ sinh mã tự động |
| **Tư duy thiết kế** | REST xoay quanh **Danh từ (Tài nguyên)**: `POST /api/submissions` | gRPC xoay quanh **Động từ (Thủ tục)**: `GradeSubmission`, `GetSubmissionHistory` |

---

## 3. Kết quả chạy thực tế & Hình ảnh minh chứng (Tiêu chí 1 & 2)

### 3.1. Phần 2 — Giải pháp `CalcGrpc` (Cổng `5200`)

#### Bước 1–3: Build giải pháp 0 lỗi & Kiểm tra mã C# sinh tự động từ `calculator.proto` (`b1-calcgrpc-build-sinh-ma.png`)
![CalcGrpc Build & Generated Code](anh/b1-calcgrpc-build-sinh-ma.png)
- **Cột trái:** `dotnet build CalcGrpc.slnx` đạt `Build succeeded — 0 Warning(s), 0 Error(s)`.
- **Cột phải:** Kiểm tra thư mục `obj/` thấy rõ hai tệp `Calculator.cs` và `CalculatorGrpc.cs` do `Grpc.Tools` tự động sinh cho cả hai phía (`CalculatorBase` ở Server và `CalculatorClient` ở Client).

#### Bước 4–7: Chạy hai cửa sổ — 4 phép Unary & 3 cơ chế chống treo (`b2-calcgrpc-unary-chongtreo.png`)
![CalcGrpc Unary and Anti-hang](anh/b2-calcgrpc-unary-chongtreo.png)
- **Cột trái (`CalcGrpcService :5200`):** Máy chủ lắng nghe HTTP/2 tại `http://localhost:5200` và ghi nhận ngoại lệ nghiệp vụ `InvalidArgument` khi máy khách chia cho 0.
- **Cột phải (`CalcGrpcClient`):** Gọi thành công 4 phép toán Unary (`30`, `7`, `56`, `25`) và bắt trọn vẹn 3 cơ chế chống treo: `InvalidArgument`, `DeadlineExceeded`, `Cancelled`.

#### Bước 8 & Luyện tập: Server Streaming bảng cửu chương, cắt luồng theo Deadline + `Sqrt` & `Countdown` (`b3-calcgrpc-streaming-luyentap.png`)
![CalcGrpc Server Streaming and Practice](anh/b3-calcgrpc-streaming-luyentap.png)
- **Minh chứng hai đầu song song:** Máy chủ gửi từng dòng bảng cửu chương 7 (`1..10`); với luồng bảng 9 đặt `deadline 700 ms` (mỗi dòng `200 ms`), luồng tự động cắt chính xác sau **4 dòng** và lan truyền hủy sang máy chủ (`Service method 'MultiplicationTable' canceled`). Hoàn thành cả bài luyện tập **`Sqrt(16) = 4`**, **`Sqrt(-4) -> InvalidArgument`** và **`Countdown(5)` (deadline `2,5 s`)** dừng sau **3 phần tử (`5, 4, 3`)**.

#### Phá thử `CalcGrpc`: Gọi HTTP/1.1 vào cổng HTTP/2 (`400`) & Tắt máy chủ (`Unavailable`) (`b4-calcgrpc-phathu.png`)
![CalcGrpc Break Tests](anh/b4-calcgrpc-phathu.png)

---

### 3.2. Phần 3 — Giải pháp `GrpcSubmissionSystem` (EduSubmit gRPC: Cổng `5000` & `5101`)

#### Bước E1–E2: Build giải pháp 3 project & Kiểm tra mã sinh `Server`/`Client` từ `grading.proto` (`e1-edusubmit-build-sinh-ma.png`)
![EduSubmit Build and Generated Code](anh/e1-edusubmit-build-sinh-ma.png)

#### Bước E3–E6: Chạy thật 3 cửa sổ (`Grading :5101` | `GrpcApi :5000` | `PowerShell REST`) (`e2-edusubmit-ba-cua-so.png`)
![EduSubmit Three Windows](anh/e2-edusubmit-ba-cua-so.png)
- **Cột 1 (`Grading.GrpcService :5101`):** Lắng nghe gRPC nội bộ và in trực tiếp `[Grading] cham bai 1001 cua SV001: 8 diem`, `1002: 3 diem`, `1003: 10 diem`.
- **Cột 2 (`Submission.GrpcApi :5000`):** Đóng vai trò cổng biên nhận JSON và gọi gRPC qua `GrpcChannel` Singleton.
- **Cột 3 (`PowerShell`):** Gửi yêu cầu bằng `Invoke-RestMethod`, nhận kết quả chấm có `grader = Grading.GrpcService`.

#### Bước E7 & BT1, BT2, BT3: Gọi gRPC trực tiếp, đo JSON vs Protobuf (`134 vs 79 B`), Streaming, Lịch sử & Socket 100 lần (`e3-edusubmit-grpcclient-bt1-bt2-bt3.png`)
![EduSubmit GrpcClient BT1 BT2 BT3](anh/e3-edusubmit-grpcclient-bt1-bt2-bt3.png)

#### Bước E8 — Kiểm thử REST & Phá thử: Sửa lỗi thiếu `answerText`, chặn HTTP/1.1 ở `:5101` & Tắt dịch vụ chấm trả `503` (`e4-edusubmit-phathu-503.png`)
![EduSubmit HTTP and 503 Break Tests](anh/e4-edusubmit-phathu-503.png)

---

## 4. Bảng Phá thử (Tiêu chí 4 — Slide 41, Slide 59, Slide 63)

### 4.1. Bảng phá thử `EduSubmit gRPC` (7 ca đối chiếu Slide 59)

| # | Thao tác phá thử | Dự đoán (trước khi chạy) | Kết quả chạy thật | Giải thích nguyên nhân |
|---:|---|---|---|---|
| **1** | Tắt `Grading.GrpcService` (`:5101`) rồi gửi `POST :5000/api/submissions` | API nộp bài không sập `500` mà trả mã `503` báo dịch vụ chấm ngừng hoạt động | **`HTTP 503 Service Unavailable`** `{"title":"Dich vu cham bai khong phan hoi","status":503,"detail":"gRPC Unavailable / DeadlineExceeded..."}` | `Submission.GrpcApi` bọc lời gọi gRPC trong `try/catch (RpcException)` kèm `deadline 3s`, chuyển lỗi nội bộ thành `503` rõ ràng ở biên |
| **2** | Đổi `"GradingUrl"` trong `appsettings.json` thành cổng `5999` không ai nghe | Tương tự tắt máy chủ chấm, trả về `503` | **`HTTP 503 Service Unavailable`** (`gRPC Unavailable: Error connecting to subchannel`) | Kênh `GrpcChannel` không mở được kết nối TCP tới cổng nội bộ `5999` |
| **3** | Gửi JSON thiếu trường `answerText` (`{"assignmentId":1,"studentId":"SV001"}`) | Code gốc bị `500 ArgumentNullException`; sau khi sửa `?? ""` sẽ trả `200` với `score = 3` | **`HTTP 200 OK`** `{"submissionId":1004,"score":3,...}` *(trước khi sửa là `500 ArgumentNullException`)* | Setter chuỗi của Protobuf C# cấm `null`. Dùng `request.AnswerText ?? ""` giúp truyền chuỗi rỗng hợp lệ |
| **4** | Gửi JSON hỏng cú pháp / thiếu `Content-Type` / gọi `GET /api/submissions` | Bị chặn ngay tại tầng REST ở cổng `5000` với `400` / `415` / `405` | **`HTTP 400`** (JSON hỏng) / **`HTTP 415`** (`text/plain`) / **`HTTP 405`** (`GET`) | Xử lý chuẩn của ASP.NET Core Minimal API ở biên ngoài trước khi chạm tới gRPC |
| **5** | Mở thẳng `http://localhost:5101/` bằng trình duyệt / HTTP 1.1 | Bị từ chối vì cổng `5101` chỉ nhận HTTP/2 | **`HTTP 400 Bad Request`** (`HTTP/1.x request was sent to an HTTP/2 only endpoint`) | `Grading.GrpcService` cấu hình Kestrel `"Protocols": "Http2"` nên từ chối kết nối HTTP/1.1 |
| **6** | Xóa khối `"Kestrel": { "Protocols": "Http2" }` của `Grading.GrpcService` | Lỗi giao thức vì chạy `http://` không TLS thì Kestrel mặc định chỉ mở HTTP/1.1 | API trả **`503`** (`gRPC Internal: ... HTTP_1_1_REQUIRED`) | gRPC bắt buộc HTTP/2; khi không dùng HTTPS/TLS (ALPN), Kestrel phải được ép chạy `Http2` rõ ràng |
| **7** | Đổi `GrpcServices="Client"` thành `"Server"` trong `Submission.GrpcApi.csproj` | Lỗi biên dịch ngay lập tức vì mất lớp `GradingServiceClient` | **Lỗi build `CS0426`**: không tồn tại kiểu `GradingServiceClient` | `Server` chỉ sinh lớp cơ sở `GradingServiceBase`, không sinh client stub |

### 4.2. Bảng phá thử hợp đồng `.proto` trên `CalcGrpc` (Slide 19 & Slide 41)

| # | Thao tác trên `CalcGrpc` | Dự đoán (trước khi chạy) | Kết quả thật | Giải thích nguyên nhân |
|---:|---|---|---|---|
| **1** | Phía client đổi **số thứ tự trường**: `double a = 2; double b = 1;` (server vẫn `a = 1; b = 2`) | Biên dịch và chạy không báo lỗi nào, nhưng phép trừ và chia bị ngược toán hạng | **`Subtract(10, 3) = -7`**, **`Divide(100, 4) = 0.04`** (sai kết quả trong im lặng!) | Trên đường dây nhị phân Protobuf **chỉ có số thứ tự `1`, `2`**, không có tên `a`, `b`; đổi số làm server gán nhầm `a` và `b` |
| **2** | Phía client đổi **tên trường**: `double so_thu_nhat = 1; double so_thu_hai = 2;` (giữ nguyên số `1`, `2`) | Vẫn chạy đúng hoàn toàn như cũ | **`Subtract(10, 3) = 7`**, **`Divide(100, 4) = 25`** (chính xác) | Tên trường chỉ có ý nghĩa trong mã nguồn của từng phía, **không đi trên dây mạng** |
| **3** | Gọi `MultiplicationTable` với `Number = 10` | Máy chủ từ chối với mã `InvalidArgument` | `Loi RPC: InvalidArgument - So phai tu 1 den 9.` | Máy chủ kiểm tra miền giá trị hợp lệ và ném `RpcException` |
| **4** | Đổi `rpc Add` thành `rpc Cong` trong `.proto` mà chưa sửa `CalculatorService.cs` | Trình biên dịch C# báo lỗi không tìm thấy phương thức để `override` | **Lỗi build `CS0115`**: `'CalculatorService.Add(...)': no suitable method found to override` | Kiểm tra hợp đồng an toàn kiểu ngay tại thời điểm biên dịch |

---

## 5. Bài tập cuối chương (BT1 – BT4, Slide 60–62)

1. **BT1 (Bắt buộc) — `GetSubmissionHistory` *(Đã cài đặt & kiểm thử)*:**
   - Khai báo đúng tên và số thứ tự trường trong [`grading.proto`](GrpcSubmissionSystem/src/Grading.GrpcService/Protos/grading.proto): `rpc GetSubmissionHistory (HistoryRequest) returns (HistoryReply)` trên tuyến `/edusubmit.grading.GradingService/GetSubmissionHistory`, với `GradeRecord` gồm đủ 6 trường (`submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `score = 4`, `feedback = 5`, `graded_at = 6`).
   - Lưu lịch sử an toàn đa luồng trong [`GradeStore.cs`](GrpcSubmissionSystem/src/Grading.GrpcService/Services/GradeStore.cs); từ chối `student_id` rỗng bằng `StatusCode.InvalidArgument`.
2. **BT2 (Khó) — `WatchSubmissions` Server Streaming *(Đã cài đặt & kiểm thử)*:**
   - Dùng `Channel<GradeRecord>` trong `GradeStore` để phát sự kiện chấm bài mới tới từng luồng đang đăng ký theo đúng `student_id` (bài của `SV002` không lọt vào luồng của `SV001`). Tự động hủy đăng ký (`Unsubscribe`) trong khối `finally` khi máy khách đóng luồng hoặc hết hạn.
   - **Khác biệt khi gỡ lỗi so với Unary:** Unary kết thúc ngay sau 1 cặp yêu cầu–phản hồi; còn Server Streaming giữ kết nối mở lâu dài, lỗi hoặc sự kiện hủy (`Cancelled`, `DeadlineExceeded`) có thể xảy ra **ở giữa luồng** sau khi đã nhận một vài phần tử, nên phải đặt breakpoint bên trong vòng `await foreach` và theo dõi log đồng thời ở cả hai đầu.
3. **BT3 (Vừa) — So sánh 100 lần gọi REST và gRPC *(Đã cài đặt & đo thực tế)*:**
   - Thêm endpoint `POST /api/grading` cùng công thức chấm điểm, dùng mã sinh viên `"BENCH"` để tắt ghi log/lưu lịch sử ở cả hai đường cho công bằng, và đếm byte thực tế trên TCP socket thông qua `SocketsHttpHandler.ConnectCallback` bọc `CountingStream`: REST tốn **55.484 B** (`112,2 ms`), gRPC tốn **43.875 B** (`85,8 ms`, bằng **79,1%** dung lượng socket của REST).
4. **BT4 (Thiết kế) — Hợp đồng `notification.proto` *(Đã thiết kế tại [`GrpcSubmissionSystem/Protos/notification.proto`](GrpcSubmissionSystem/Protos/notification.proto))*:**
   - `rpc SendNotification (SendNotificationRequest) returns (SendNotificationReply)` (**Unary**): Dùng khi dịch vụ khác yêu cầu gửi 1 thông báo và chỉ cần nhận lại ngay xác nhận `notification_id`, `accepted`.
   - `rpc WatchNotifications (WatchNotificationsRequest) returns (stream Notification)` (**Server Streaming**): Dùng khi cổng thông báo/bảng điều khiển mở kết nối một lần để liên tục nhận các thông báo mới đẩy về theo thời gian thực.
   - `enum NotificationKind` luôn dành giá trị `0` cho `NOTIFICATION_KIND_UNSPECIFIED` theo chuẩn `proto3` để đảm bảo tương thích ngược khi máy khách cũ không truyền trường này.

---

## 6. Câu hỏi Ôn tập và Thảo luận (Slide 66)

### Ôn tập
- **Câu 1 (Vai trò Client Stub & Server Stub):** Luồng dữ liệu đi qua 6 chặng: `Mã máy khách` $\rightarrow$ `Client Stub` (đóng gói đối tượng C# thành mảng byte Protobuf) $\rightarrow$ `HTTP/2 qua mạng` $\rightarrow$ `Server Stub` (mở gói byte thành đối tượng, định tuyến vào phương thức dịch vụ) $\rightarrow$ `Hàm nghiệp vụ C#` trả kết quả ngược lại theo chiều tương tự.
- **Câu 3 (Ba trụ cột giúp gRPC vượt qua RPC cổ điển):** (1) Chạy trên chuẩn web **HTTP/2** (đa luồng trên 1 kết nối, dễ đi qua hạ tầng mạng hiện đại hơn DCE/DCOM), (2) **Protocol Buffers** (nhị phân gọn nhẹ, trung lập ngôn ngữ, sinh mã đa nền tảng C#/Go/Java/Python), (3) Hỗ trợ sẵn **4 kiểu gọi** (Unary, Server Streaming, Client Streaming, Bidirectional Streaming).
- **Câu 5 (So sánh Protobuf và JSON):** Kích thước nhỏ hơn rõ rệt (`79 B` vs `134 B` cho 1 yêu cầu; `79,1%` trên socket 100 lần); đóng/mở gói nhị phân theo khuôn nhanh hơn phân tích chuỗi văn bản; kiểm tra kiểu chặt chẽ ở **thời điểm biên dịch** thay vì lúc chạy.
- **Câu 6 (Ý nghĩa `field number`):** Là thẻ định danh duy nhất của trường trên đường truyền nhị phân (thay cho tên trường). Đổi số thứ tự sau khi triển khai sẽ làm các dịch vụ đọc nhầm dữ liệu sang trường khác hoặc giải mã lỗi mà trình biên dịch không thể cảnh báo.
- **Câu 9 (`GrpcServices="Server"` và cách khai báo ở `Submission.GrpcApi`):** `GrpcServices="Server"` yêu cầu `Grpc.Tools` sinh lớp cơ sở `*Base` cho phía cung cấp dịch vụ. Ngược lại, `Submission.GrpcApi` là bên **đi gọi** dịch vụ chấm nên khai báo `<Protobuf Include="../Grading.GrpcService/Protos/grading.proto" GrpcServices="Client" />` và cài 3 gói `Google.Protobuf`, `Grpc.Net.Client`, `Grpc.Tools`.
- **Câu 10 (Luồng đầy đủ REST $\rightarrow$ gRPC $\rightarrow$ REST):** Máy khách ngoài gửi **JSON qua HTTP/1.1** tới `POST :5000/api/submissions` *(ranh giới ngoài)* $\rightarrow$ `Submission.GrpcApi` bind thành C# `record`, chuyển sang đối tượng `GradeSubmissionRequest` $\rightarrow$ Client Stub đóng gói thành **Protobuf qua HTTP/2** gửi tới `:5101/edusubmit.grading.GradingService/GradeSubmission` *(ranh giới nội bộ)* $\rightarrow$ `Grading.GrpcService` tính điểm, trả `GradeSubmissionReply` qua Protobuf $\rightarrow$ `Submission.GrpcApi` đổi sang `SubmissionResult` **JSON** trả `200 OK` cho máy khách ngoài.

### Thảo luận
- **Thách thức khi dùng gRPC trực tiếp cho trình duyệt:** Fetch/XHR của trình duyệt không cho phép kiểm soát khung HTTP/2 và đọc HTTP/2 trailers (`grpc-status`), dữ liệu nhị phân khó đọc bằng DevTools F12, và khó tận dụng HTTP Cache/CDN như `GET` của REST. Chỉ khả thi khi thêm lớp dịch trung gian **gRPC-Web** (qua Envoy proxy hoặc middleware `Grpc.AspNetCore.Web`).
- **Chiến lược quản lý phiên bản `.proto` khi cần bỏ/đổi kiểu trường:** Không bao giờ tái sử dụng hay đổi kiểu của số thứ tự cũ; đánh dấu **`reserved <số_cũ>; reserved "<tên_cũ>";`** để chặn dùng nhầm, thêm trường mới với **số thứ tự mới**, hoặc khi thay đổi lớn không tương thích thì tách sang **`package edusubmit.grading.v2;`**.
- **Chọn REST nội bộ, gRPC hay Hàng đợi cho giao tiếp API $\leftrightarrow$ Dịch vụ chấm của EduSubmit?**
  - Nếu chấm nhanh (vài chục ms) và sinh viên cần nhận điểm ngay: chọn **gRPC** (hợp đồng chặt, nhị phân gọn, độ trễ thấp, có deadline rõ ràng).
  - Nếu chấm bài nặng (biên dịch code, chạy bộ test mất 1–2 phút): gRPC đồng bộ sẽ làm treo yêu cầu hoặc chạm deadline; khi đó phải chuyển sang **Hàng đợi (RabbitMQ — Bài 6)** để nhận bài trả `202 Accepted` ngay, worker chấm ngầm xong báo lại qua SignalR (Bài 3).

---

## 7. Hướng dẫn khởi chạy và kiểm thử

### 7.1. Chạy `CalcGrpc` (Phần 2 — Cổng `5200`)
```powershell
cd CalcGrpc
dotnet build CalcGrpc.slnx

# Cửa sổ 1: Máy chủ gRPC
dotnet run --project src/CalcGrpcService --urls http://localhost:5200

# Cửa sổ 2: Máy khách gRPC
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

### 7.2. Chạy `GrpcSubmissionSystem` (Phần 3 — Cổng `5101` & `5000`)
```powershell
cd GrpcSubmissionSystem
dotnet build GrpcSubmissionSystem.slnx

# Cửa sổ 1: Dịch vụ chấm nội bộ (HTTP/2 gRPC cổng 5101)
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101

# Cửa sổ 2: API nộp bài biên ngoài (REST cổng 5000 -> gọi gRPC 5101)
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000

# Cửa sổ 3: Máy khách gRPC trực tiếp (Đo JSON/Protobuf + BT1 + BT2 + BT3)
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101 http://localhost:5000
```
Mở [`GrpcSubmissionSystem/requests.http`](GrpcSubmissionSystem/requests.http) bằng REST Client trong VS Code để kiểm thử toàn bộ 10 kịch bản REST và ca phá thử `503`.
