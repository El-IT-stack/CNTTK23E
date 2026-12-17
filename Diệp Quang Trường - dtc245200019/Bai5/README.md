# Bài 5: Giao tiếp giữa các dịch vụ với gRPC (`CalcGrpc` & `EduSubmit gRPC`)

Thư mục `Bai5` triển khai đầy đủ nội dung **Bài 5** (*Lý thuyết RPC → `CalcGrpc` → `EduSubmit gRPC` & `LoiGiai` BT1–BT4*) trên **.NET 10 SDK**.

---

## 1. Cấu trúc thư mục

```text
Bai5/
├── CalcGrpc/                                 # Phần 2 (Slides 31–46): Ví dụ CalcGrpc + Luyện tập A/B
│   ├── CalcGrpc.slnx
│   ├── .gitignore
│   └── src/
│       ├── CalcGrpcService/                  # gRPC Server (HTTP/2, cổng 5200)
│       │   ├── Protos/calculator.proto
│       │   ├── Services/CalculatorService.cs
│       │   ├── appsettings.json              # Kestrel EndpointDefaults.Protocols = Http2
│       │   └── Program.cs
│       └── CalcGrpcClient/                   # Console gRPC Client (Unary, Errors, Deadline, Cancel, Streaming)
│           └── Program.cs
│
├── GrpcSubmissionSystem/                     # Phần 3 (Slides 48–63): EduSubmit gRPC
│   ├── GrpcSubmissionSystem.slnx             # Chứa 3 project chính trong src/
│   ├── .gitignore
│   ├── requests.http                         # 8 kịch bản REST qua cổng 5000 (tiêu chí 2)
│   ├── src/
│   │   ├── Grading.GrpcService/              # gRPC Server chấm bài + BT1 GetSubmissionHistory (cổng 5101)
│   │   │   ├── Protos/grading.proto
│   │   │   ├── Services/GradingService.cs
│   │   │   └── appsettings.json              # Kestrel Http2
│   │   ├── Submission.GrpcApi/               # REST Gateway biên ngoài (cổng 5000) -> gọi gRPC (:5101)
│   │   └── Submission.GrpcClient/            # Console gọi thẳng gRPC :5101, test BT1 & đo JSON vs Protobuf
│   │
│   └── LoiGiai/                              # Bài tập cuối chương BT1–BT4 (tách khỏi .slnx chính)
│       ├── Grading.GrpcService/              # Thêm BT2 WatchSubmissions (Channel) & BT3 bỏ qua BENCH
│       ├── Submission.GrpcApi/               # Thêm REST POST /api/grading (:5102) cho BT3
│       ├── Submission.GrpcClient/            # Chạy demo BT2 + BT1 + BT3 đo byte TCP socket thực tế
│       ├── Protos/notification.proto         # BT4: NotificationService + enum NotificationKind
│       └── requests-loigiai.http
│
├── anh/                                      # 14 ảnh minh họa từng bước (B1–B8, E1–E8, BT1–BT4)
│   ├── calc-b1-solution-build.png
│   ├── calc-b2-b3-proto-sinh-ma.png
│   ├── calc-b4-b5-service-http2.png
│   ├── calc-b6-b7-unary-loi-deadline.png
│   ├── calc-b8-streaming-phathu.png
│   ├── edu-e1-solution-build.png
│   ├── edu-e2-proto-sinh-ma.png
│   ├── edu-e3-e4-khoi-dong-http2-gateway.png
│   ├── edu-e5-e6-rest-to-grpc.png
│   ├── edu-e7-grpc-client-protobuf-size.png
│   ├── edu-e8-phathu.png
│   ├── loigiai-bt1-bt2-watch.png
│   ├── loigiai-bt3-benchmark-100.png
│   └── loigiai-bt4-notification-proto.png
└── README.md
```

---

## 2. Hướng dẫn build & chạy

### Phần A — `CalcGrpc` (cổng `5200`, HTTP/2)

```powershell
cd d:\PTUDPT\code_demo\Bai5\CalcGrpc
dotnet build CalcGrpc.slnx

# Terminal 1 (Server)
dotnet run --project src\CalcGrpcService --urls http://localhost:5200

# Terminal 2 (Client)
dotnet run --project src\CalcGrpcClient -- http://localhost:5200
```

### Phần B — `GrpcSubmissionSystem` (API `:5000` → gRPC `:5101`)

```powershell
cd d:\PTUDPT\code_demo\Bai5\GrpcSubmissionSystem
dotnet build GrpcSubmissionSystem.slnx

# Terminal 1 (gRPC Server)
dotnet run --project src\Grading.GrpcService --urls http://localhost:5101

# Terminal 2 (REST Gateway)
dotnet run --project src\Submission.GrpcApi --urls http://localhost:5000

# Terminal 3 (Client gRPC trực tiếp + đo JSON/Protobuf + test BT1)
dotnet run --project src\Submission.GrpcClient -- http://localhost:5101
```

### Phần C — `GrpcSubmissionSystem\LoiGiai` (BT1–BT4)

```powershell
cd d:\PTUDPT\code_demo\Bai5\GrpcSubmissionSystem\LoiGiai

# Terminal 1 (gRPC Server hỗ trợ WatchSubmissions + BENCH)
dotnet run --project Grading.GrpcService --urls http://localhost:5101

# Terminal 2 (REST Gateway :5000 + REST Benchmark /api/grading :5102)
dotnet run --project Submission.GrpcApi --urls "http://localhost:5000;http://localhost:5102"

# Terminal 3 (Demo BT2 WatchSubmissions, BT1 History, BT3 Benchmark 100 lượt)
dotnet run --project Submission.GrpcClient -- http://localhost:5101 http://localhost:5102
```

---

## 3. Kết quả chạy thực tế & Ảnh minh họa từng bước

### 3.1. `CalcGrpc` — Minh họa từng bước B1 → B8 (Slide 31–46)

- **Bước B1 — Tạo solution, 2 project, cài gói NuGet & `dotnet build CalcGrpc.slnx`:** đạt **0 Warning(s), 0 Error(s)**.

![CalcGrpc B1 - Build Solution](./anh/calc-b1-solution-build.png)

- **Bước B2–B3 — Hợp đồng `calculator.proto` & `<Protobuf GrpcServices="Server|Client" />`:** biên dịch sinh tự động `Calculator.cs` và `CalculatorGrpc.cs` (`CalculatorBase` ở server, `CalculatorClient` ở client) trong thư mục `obj\Debug\net10.0\`.

![CalcGrpc B2-B3 - Hợp đồng proto và mã sinh](./anh/calc-b2-b3-proto-sinh-ma.png)

- **Bước B4–B5 — Hiện thực `CalculatorService : CalculatorBase` & cấu hình Kestrel HTTP/2 (`:5200`):** cài đặt `AddGrpc()`, `MapGrpcService<CalculatorService>()`, ép `"Protocols": "Http2"` trong `appsettings.json` (gửi HTTP/1.1 trực tiếp vào `:5200` trả `HTTP/1.1 400 Bad Request`).

![CalcGrpc B4-B5 - CalculatorService và HTTP/2](./anh/calc-b4-b5-service-http2.png)

- **Bước B6–B7 — Máy khách gọi Unary, Xử lý lỗi, Deadline, Cancel & Bài A (`Sqrt`):**
  - Unary: `Add(10, 20) = 30`, `Subtract(10, 3) = 7`, `Multiply(7, 8) = 56`, `Divide(100, 4) = 25`.
  - Lỗi / Deadline / Hủy: `Divide(10, 0)` → `InvalidArgument - Khong the chia cho 0.`; deadline `-1 ms` → `DeadlineExceeded`; hủy token → `Cancelled`.
  - Bài A: `Sqrt(16) = 4`, `Sqrt(-4)` → `InvalidArgument - So am khong co can bac hai.`.

![CalcGrpc B6-B7 - Unary, lỗi, deadline, hủy và Sqrt](./anh/calc-b6-b7-unary-loi-deadline.png)

- **Bước B8 — Server Streaming (`MultiplicationTable`), Bài B (`Countdown`) & Phá thử:**
  - `MultiplicationTable(7)` nhận đủ 10 dòng; `MultiplicationTable(9)` delay `200 ms` với deadline `700 ms` nhận 4 dòng đầu rồi cắt bằng `DeadlineExceeded` (server ghi `TaskCanceledException`); `MultiplicationTable(10)` → `InvalidArgument - So phai tu 1 den 9.`.
  - Bài B: `Countdown(5)` với deadline `2.5s` nhận 3 tick (`5`, `4`, `3`) rồi `DeadlineExceeded`.

![CalcGrpc B8 - Server streaming, Countdown và Phá thử](./anh/calc-b8-streaming-phathu.png)

### 3.2. `EduSubmit gRPC` — Minh họa từng bước E1 → E7 (Slide 51–58)

- **Bước E1 — Tạo solution `GrpcSubmissionSystem.slnx` (3 project) & build 0 lỗi:**

![EduSubmit E1 - Build Solution 3 project](./anh/edu-e1-solution-build.png)

- **Bước E2 — Hợp đồng `grading.proto` (kèm BT1 `GetSubmissionHistory`) & mã sinh Server/Client:**

![EduSubmit E2 - grading.proto và mã sinh](./anh/edu-e2-proto-sinh-ma.png)

- **Bước E3–E4 — Khởi động `Grading.GrpcService (:5101, Http2)` & `Submission.GrpcApi (:5000, DI)`:**
  - `Grading.GrpcService` chỉ nói HTTP/2 (HTTP/1.1 probe trả `400 Bad Request`).
  - `Submission.GrpcApi` đăng ký `GrpcChannel` singleton vào DI; `GET http://localhost:5000/` → `200 OK`.

![EduSubmit E3-E4 - Khởi động hai dịch vụ](./anh/edu-e3-e4-khoi-dong-http2-gateway.png)

- **Bước E5–E6 — Luồng `POST /api/submissions` (`:5000`) → `Grading.GrpcService` (`:5101`) → JSON:**
  - `POST /api/submissions` (SV001, `assignmentId: 1, 2`) → `200 OK`: `score=8`, `score=10`, `grader="Grading.GrpcService"`.
  - `GET /api/submissions/SV001/history` (BT1 qua REST) → `200 OK`.
  - Log console phía `Grading.GrpcService` in `[Grading] cham bai ...`.

![EduSubmit E5-E6 - REST tới gRPC và Log hai phía](./anh/edu-e5-e6-rest-to-grpc.png)

- **Bước E7 — Gọi trực tiếp `Submission.GrpcClient` (`:5101`), test BT1 & đo JSON vs Protobuf:**

Đo trực tiếp trong `Submission.GrpcClient` (với 5 byte framing gRPC = 1 byte cờ nén + 4 byte độ dài thông điệp):

| Đối tượng đo | REST / JSON | gRPC / Protobuf | Tỷ lệ / Ghi chú |
| --- | --- | --- | --- |
| **Nội dung 1 yêu cầu** (`GradeSubmissionRequest`) | `134 B` | `79 B` (74 B payload + 5 B khung) | Nhỏ hơn **41%** (còn ~59%); Protobuf không truyền tên trường (`submissionId`, `answerText`...), chỉ truyền số thứ tự trường + độ dài + giá trị. Hex: `08E90710011A055356303031223C...` |
| **Nội dung 1 phản hồi** (`GradeSubmissionReply`) | `127 B` | `84 B` (79 B payload + 5 B khung) | Nhỏ hơn **33.9%**. |
| **Tổng 1 cặp req + rep** | `261 B` | `163 B` | Còn **62.5%** kích thước nội dung. |
| **100 lượt gọi trên TCP socket** *(LoiGiai BT3, cùng máy)* | `59,500 B` (gửi `31,000 B`, nhận `28,500 B`) | `47,700 B` (gửi `36,100 B`, nhận `11,600 B`) | gRPC tiết kiệm **19.8%** tổng băng thông TCP thực tế (Header HTTP/2 + framing làm tỷ lệ thu hẹp từ ~41% payload xuống ~20% wire bytes). |
| **Thời gian 100 lượt** *(cùng máy localhost)* | `23 ms` | `32 ms` | Với gói tin nhỏ trên cùng máy (`localhost`), gRPC **không tự động nhanh hơn** REST; lợi thế độ trễ của gRPC thể hiện rõ khi qua mạng thật, gọi song song multiplexing trên 1 kết nối TCP, payload lớn hoặc streaming. |

![EduSubmit E7 - Submission.GrpcClient và đo JSON vs Protobuf](./anh/edu-e7-grpc-client-protobuf-size.png)

---

## 4. Giải thích thiết kế & Kiến trúc (Tiêu chí 3)

### 4.1. Trả lời 5 câu hỏi thiết kế gRPC cho `EduSubmit` (Slide 50)

1. **Ranh giới:** `Submission.GrpcApi` (ở biên ngoài, hướng máy khách) gọi nội bộ sang `Grading.GrpcService` (sau tường lửa). Trình duyệt/client ngoài chỉ giao tiếp REST/JSON ở cổng `5000`. Khi sinh viên nộp bài, API cần nhận điểm và nhận xét ngay để phản hồi → chọn **RPC đồng bộ** (`await client.GradeSubmissionAsync(...)`).
2. **Thủ tục:** Động từ mô tả hành động: `rpc GradeSubmission (GradeSubmissionRequest) returns (GradeSubmissionReply);` (kiểu **Unary**: 1 yêu cầu → 1 phản hồi). Ngoài ra mở rộng `GetSubmissionHistory` (Unary, BT1) và `WatchSubmissions` (Server Streaming, BT2).
3. **Thông điệp:**
   - Đầu vào `GradeSubmissionRequest`: `int32 submission_id = 1`, `int32 assignment_id = 2`, `string student_id = 3`, `string answer_text = 4`.
   - Đầu ra `GradeSubmissionReply`: `int32 submission_id = 1`, `int32 score = 2`, `string feedback = 3`, `string grader = 4`.
   - Lịch sử BT1: `HistoryRequest { string student_id = 1 }`, `HistoryReply { string student_id = 1; repeated GradeRecord records = 2 }`, `GradeRecord` (`submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `score = 4`, `feedback = 5`, `graded_at = 6`).
4. **Lỗi và thời gian:** Đặt `deadline: DateTime.UtcNow.AddSeconds(3)` và truyền `cancellationToken: httpContext.RequestAborted` để hủy khi người dùng ngắt kết nối. Khi dịch vụ chấm tắt/hỏng hoặc quá hạn (`RpcException`), `Submission.GrpcApi` bắt lỗi và trả về **HTTP `503 Service Unavailable`** rõ ràng cho client thay vì văng `500`. Dữ liệu thiếu (`studentId` hoặc `answerText` rỗng) trả về **HTTP `400 Bad Request`**.
5. **Kết nối & Hợp đồng:** `Submission.GrpcApi` đăng ký `GrpcChannel.ForAddress(gradingUrl)` đọc từ `appsettings.json` (`"GradingUrl": "http://localhost:5101"`) và `GradingServiceClient` dạng `Singleton` trong DI để tái sử dụng 1 kết nối HTTP/2. Tệp `Protos/grading.proto` đặt tập trung trong `Grading.GrpcService` (đóng vai trò **Server**), còn `Submission.GrpcApi` và `Submission.GrpcClient` tham chiếu chung tệp này với vai trò **Client**.

### 4.2. Vì sao một tệp `.proto` lại sinh `GrpcServices="Server"` và `GrpcServices="Client"`?

Khi biên dịch bằng `Grpc.Tools` (`protoc` + C# plugin), mọi dự án cùng trỏ vào **một bản hợp đồng `.proto` duy nhất** (đặt ở project Server; hai project gọi trỏ qua đường dẫn tương đối `..\Grading.GrpcService\Protos\grading.proto`) để đảm bảo đồng bộ tuyệt đối và phát hiện lệch hợp đồng ngay lúc compile:
- Phía cài `<Protobuf ... GrpcServices="Server" />`: sinh ra các lớp Message + lớp trừu tượng cơ sở (`Calculator.CalculatorBase`, `GradingService.GradingServiceBase`) để service kế thừa và `override` thủ tục. Client không sinh `Base` nên không thể vô tình cài đặt nhầm phía server.
- Phía cài `<Protobuf ... GrpcServices="Client" />`: sinh ra các lớp Message + client stub (`Calculator.CalculatorClient`, `GradingService.GradingServiceClient`) chỉ chứa phương thức gọi (`XxxAsync`, server stream) giúp gọi hàm qua mạng gọn như gọi hàm cục bộ.
- Mã sinh tự động nằm trong thư mục `obj/` (đã loại trừ trong `.gitignore`), không chỉnh sửa bằng tay.

### 4.3. So sánh API hướng máy khách (biên ngoài) và API nội bộ (bên trong)

| Tiêu chí | API hướng máy khách (Cửa trước — `Submission.GrpcApi :5000`) | API nội bộ (Cửa sau — `Grading.GrpcService :5101`) |
| --- | --- | --- |
| **Đối tượng gọi** | Trình duyệt web, mobile app, REST Client, bên thứ ba | Các microservice nội bộ gọi lẫn nhau (`Submission.GrpcApi`, `GrpcClient`) |
| **Công nghệ & định dạng** | REST / GraphQL dùng **JSON** (văn bản dễ đọc, dễ debug bằng trình duyệt/curl) | **gRPC** dùng **Protocol Buffers** (nhị phân) trên **HTTP/2** |
| **Kiểm tra kiểu & hợp đồng** | OpenAPI/SDL; chủ yếu kiểm tra khi chạy (runtime) | Tệp `.proto` chặt chẽ; kiểm tra kiểu ngay lúc **biên dịch** |
| **Streaming & hiệu năng** | Hạn chế (cần SignalR/SSE/WebSocket riêng); chi phí parse JSON cao hơn | Hỗ trợ sẵn 4 kiểu gọi (Unary + 3 loại Streaming); multiplexing trên 1 kết nối TCP |
| **Kết luận kiến trúc** | gRPC **không thay thế** REST ở biên ngoài: hệ thống chuẩn dùng **REST/GraphQL ở cửa trước** để tương thích mọi client và **gRPC ở bên trong** để tối ưu giao tiếp nội bộ. |

---

## 5. Phá thử (Break-tests — Tiêu chí 4)

### 5.1. Bảng phá thử `CalcGrpc` (Slide 41)

| # | Thao tác phá thử | Dự đoán trước khi chạy | Kết quả thật quan sát được | Giải thích |
| --- | --- | --- | --- | --- |
| 1 | Gửi HTTP/1.1 (`GET http://localhost:5200/`) trực tiếp vào `CalcGrpcService` | Server từ chối với HTTP 400 vì endpoint ép HTTP/2 | `HTTP/1.1 400 Bad Request \| Connection: close \| Content-Type: text/plain` | Dịch vụ gRPC chạy trên Kestrel đã cấu hình `"Protocols": "Http2"`, trình duyệt/HTTP/1.1 không nói HTTP/2 nên bị từ chối. |
| 2 | Xóa cấu hình `"Kestrel": { "EndpointDefaults": { "Protocols": "Http2" } }` khi chạy `http://` | Client không thương lượng được HTTP/2 không TLS | `RpcException: Internal (HTTP_1_1_REQUIRED)` | Khi không có TLS (`http://` thay vì `https://`), Kestrel mặc định rơi về HTTP/1.1 nên gRPC client báo thiếu HTTP/2. |
| 3 | Tắt `CalcGrpcService` rồi chạy `CalcGrpcClient` | Client báo lỗi không kết nối được (`Unavailable`) | `RpcException: StatusCode.Unavailable ("Error connecting to subchannel.")` | Không có tiến trình lắng nghe ở cổng `5200`. |
| 4 | Đặt `MultiplicationTable` với `Number = 10` hoặc `Divide(10, 0)` | Server từ chối dữ liệu không hợp lệ bằng `InvalidArgument` | `InvalidArgument - "So phai tu 1 den 9."` / `"Khong the chia cho 0."` | Server chủ động kiểm tra đầu vào và ném `RpcException(StatusCode.InvalidArgument, ...)`. |
| 5 | Đổi số thứ tự trường ở `.proto` client (`a = 2; b = 1`) hoặc đổi tên (`so_thu_nhat = 1`) | Đổi số thứ tự → sai logic âm thầm; đổi tên → vẫn chạy đúng | Đổi số: `Subtract(10, 3) = -7`; đổi tên: `Subtract(10, 3) = 7` | Trên dây Protobuf **chỉ gửi số thứ tự trường**, không gửi tên trường. Đã phát hành `.proto` tuyệt đối không đổi số thứ tự. |

### 5.2. Bảng phá thử `EduSubmit gRPC` (Slide 59 — kèm lỗi `answerText` đã sửa)

| # | Thao tác phá thử | Dự đoán trước khi chạy | Kết quả thật quan sát được | Giải thích |
| --- | --- | --- | --- | --- |
| 1 | Tắt `Grading.GrpcService (:5101)` rồi gọi `POST http://localhost:5000/api/submissions` | `Submission.GrpcApi` bắt `RpcException` và trả `503`, không trả `500` | `HTTP 503 ServiceUnavailable`: `{"title":"Dich vu cham bai khong phan hoi","status":503,"detail":"gRPC DeadlineExceeded: "}` | Khi server gRPC chết, subchannel thử kết nối lại cho tới hết hạn `deadline: 3s` và ném `RpcException`; API biên ánh xạ thành `503` sạch sẽ. |
| 2 | Gửi `POST /api/submissions` thiếu `answerText` (`{"assignmentId":1,"studentId":"SV001"}`) | Trước khi sửa: lỗi `500 ArgumentNullException`; sau khi sửa: trả `400 BadRequest` | `HTTP 400 BadRequest`: `{"error":"Thieu answerText hoac answerText rong."}` | **Lỗi thật của code gốc giáo trình:** Protobuf không chấp nhận giá trị `null` cho `string` nên gán trực tiếp `AnswerText = submission.AnswerText` sẽ văng `ArgumentNullException` (HTTP 500). Đã khắc phục bằng kiểm tra `string.IsNullOrWhiteSpace(request.AnswerText)` trả về HTTP `400`. |
| 3 | Gửi `POST /api/submissions` thiếu `studentId` | API biên chặn và trả `400 BadRequest` | `HTTP 400 BadRequest`: `{"error":"Thieu studentId."}` | Validation ở Minimal API biên ngoài trước khi gọi gRPC nội bộ. |
| 4 | Gửi JSON sai cú pháp (`{ broken json`) tới `:5000` | ASP.NET Core từ chối bind model JSON và trả `400` | `HTTP 400 BadRequest` | Phần REST ở cửa trước xử lý lỗi parsing JSON chuẩn của HTTP API. |
| 5 | Gửi HTTP/1.1 (`GET http://localhost:5101/`) trực tiếp vào `Grading.GrpcService` | Server gRPC nội bộ từ chối với HTTP `400` | `HTTP/1.1 400 Bad Request \| Connection: close` | Chứng minh dịch vụ nội bộ chỉ nói HTTP/2 và không phục vụ trình duyệt trực tiếp. |
| 6 | Gọi `GetSubmissionHistory` (gRPC `:5101`) với `student_id = ""` | Server trả `RpcException(InvalidArgument)` | `Loi RPC: InvalidArgument (Thieu student_id.)` | Validation hợp đồng BT1 phía gRPC Server. |

![EduSubmit E8 - Phá thử các tình huống lỗi](./anh/edu-e8-phathu.png)

---

## 6. Bài tập cuối chương (BT1 – BT4)

- **BT1 (`GetSubmissionHistory` — Bắt buộc):** Cài đặt ngay trong cả `src/Grading.GrpcService` và `LoiGiai/Grading.GrpcService` với đúng hợp đồng trên `/edusubmit.grading.GradingService/GetSubmissionHistory` (`HistoryRequest { student_id = 1 }`, `HistoryReply { student_id = 1; repeated GradeRecord records = 2 }`, `GradeRecord` trường `1..6`), đồng thời nối thêm endpoint REST `GET /api/submissions/{studentId}/history`.
- **BT2 (`WatchSubmissions` — Server Streaming theo `student_id`):** Sử dụng `Channel<GradeRecord>` (`SubmissionBroadcaster` trong `GradeHistoryStore`). Trong chạy thật ở `LoiGiai`, subscriber theo dõi `SV001` đã nhận chính xác `2/2` bài (`2001`, `2003`) và tự động lọc bỏ bài của `SV002` (`2002`).
  - *Khác biệt khi gỡ lỗi so với Unary:* Ở Unary, lỗi xảy ra tức thì cho 1 cặp req/rep; ở Server Streaming, kết nối giữ mở lâu dài qua `await foreach`, lỗi (`OperationCanceledException`, `DeadlineExceeded`) có thể xảy ra **giữa dòng dữ liệu**, bắt buộc phải kiểm tra log đồng thời hai phía (`[Watch] mo luong`, `[Grading] cham bai`, `[Watch] dong luong`) và giải phóng subscriber trong khối `finally` để tránh rò rỉ bộ nhớ.

![LoiGiai BT1 & BT2 - WatchSubmissions Server Streaming và History](./anh/loigiai-bt1-bt2-watch.png)

- **BT3 (Benchmark 100 lượt REST vs gRPC với `studentId = "BENCH"`):** Dùng `SocketsHttpHandler.ConnectCallback` bọc `NetworkStream` bằng `ByteCountingStream` để đếm byte TCP thật trên dây; bỏ qua ghi log & lưu lịch sử khi `studentId == "BENCH"` để hai bên công bằng. Kết quả: **gRPC `47,700 B` (`32 ms`) vs REST `59,500 B` (`23 ms`)** → gRPC tiết kiệm **19.8%** băng thông TCP.

![LoiGiai BT3 - Benchmark 100 lượt REST vs gRPC](./anh/loigiai-bt3-benchmark-100.png)

- **BT4 (`LoiGiai/Protos/notification.proto`):** Hợp đồng dịch vụ thông báo gồm `NotificationService` với 2 RPC (`SendNotification` kiểu **Unary** vì cần nhận `notification_id` và `accepted` xác nhận đã tiếp nhận; `WatchNotifications` kiểu **Server Streaming** để mở 1 kết nối nhận luồng thông báo đẩy về liên tục) và `enum NotificationKind` có phần tử đầu tiên `NOTIFICATION_KIND_UNSPECIFIED = 0` theo chuẩn proto3. Kiểm tra bằng `protoc.exe`: biên dịch thành công (`exit code = 0`, descriptor `1127 bytes`).

![LoiGiai BT4 - Hợp đồng notification.proto](./anh/loigiai-bt4-notification-proto.png)

---

## 7. Trả lời 3 câu hỏi đầu giờ & Câu hỏi ôn tập / thảo luận

### 7.1. Ba câu hỏi đầu giờ (Slide 65)

1. **Hàm chấm bài chuyển sang máy khác, làm sao chỗ gọi vẫn viết một dòng như gọi hàm cục bộ?**
   Có thể gọi qua `await client.GradeSubmissionAsync(req);`. **Client stub** do `Grpc.Tools` sinh ra từ `.proto` lo toàn bộ việc đóng gói Protobuf, gửi qua HTTP/2 và mở gói phản hồi. Tuy nhiên khác với hàm cục bộ ở chỗ lập trình viên vẫn phải bắt `RpcException` và đặt `deadline` + `CancellationToken` đề phòng mạng đứt hoặc server chậm.
2. **Vì sao trình duyệt của sinh viên KHÔNG gọi thẳng dịch vụ chấm bài?**
   Thứ nhất, `Grading.GrpcService` chỉ lắng nghe **HTTP/2 + Protobuf nhị phân** (trình duyệt gọi HTTP/1.1 trực tiếp nhận HTTP `400`). Thứ hai, đây là dịch vụ **nội bộ** sau tường lửa (không có CORS, xác thực người dùng, hay giới hạn tải cho web). `Submission.GrpcApi` đứng ở biên ngoài đóng vai trò Gateway nhận REST/JSON rồi chuyển tiếp sang gRPC.
3. **Cùng một bài nộp, JSON (REST) hay Protobuf (gRPC) nhỏ hơn, nhỏ hơn bao nhiêu?**
   **Protobuf nhỏ hơn rõ rệt:** với 1 `GradeSubmissionRequest`, payload Protobuf + 5 byte frame tốn **`79 B`** so với JSON **`134 B`** (tiết kiệm **41%**, chỉ còn 59%) vì Protobuf không gửi tên trường. Tính cả header HTTP trên 100 lượt đo TCP socket thật, gRPC tốn **`47,700 B`** so với REST **`59,500 B`** (tiết kiệm **19.8%**).

### 7.2. Câu hỏi ôn tập & thảo luận cuối chương (Slide 66)

- **Vai trò Client Stub & Server Stub:** Client Stub đóng gói tham số (marshalling) thành byte Protobuf gửi qua HTTP/2 rồi mở gói phản hồi; Server Stub nhận byte từ mạng, mở gói (unmarshalling) thành C# object, gọi phương thức service nghiệp vụ rồi đóng gói kết quả trả lại client.
- **Ba trụ cột của gRPC khác RPC cổ điển:** (1) **HTTP/2** (chuẩn web đi qua tường lửa, multiplexing nhiều luồng trên 1 TCP socket, nén header HPACK); (2) **Protocol Buffers** (IDL `.proto` kiểm tra kiểu lúc biên dịch + nhị phân gọn nhẹ); (3) **4 mô hình gọi** (Unary, Server Streaming, Client Streaming, Bidirectional Streaming).
- **Ý nghĩa `field number` trong `.proto`:** Là định danh nhị phân thực sự đi trên dây (`1`, `2`, `3`...). Vì tên trường không đi trên dây nên có thể đổi tên biến khi refactor, nhưng **tuyệt đối không đổi `field number` hay kiểu dữ liệu** sau khi phát hành; khi xóa trường cũ cần đánh dấu `reserved` để tránh máy khách cũ giải mã sai dữ liệu; nâng cấp lớn nên dùng `package` phiên bản mới (`v2`).
- **Nếu dùng gRPC nói chuyện trực tiếp với trình duyệt:** Trình duyệt không cho JavaScript kiểm soát trực tiếp HTTP/2 frame & trailer `grpc-status` nên không gọi thuần gRPC được, gây khó gỡ lỗi (dữ liệu nhị phân, mất hỗ trợ cache HTTP GET mặc định). Giải pháp khả thi khi thật sự cần gọi từ trình duyệt là dùng proxy chuyển đổi **gRPC-Web**, nhưng với đa số hệ thống web vẫn nên giữ **REST/GraphQL** ở cửa trước và **gRPC** ở bên trong.
- **Chọn REST nội bộ, gRPC hay Hàng đợi cho giao tiếp `API <-> Dịch vụ chấm` của EduSubmit?**
  - Cần trả điểm ngay (chấm nhanh dưới vài trăm ms) → chọn **gRPC** (hợp đồng chặt chẽ, tiết kiệm băng thông, có deadline).
  - Nếu bài chấm nặng mất hàng phút (ví dụ chạy unit test code nộp của 500 sinh viên) → không nên giữ kết nối HTTP/gRPC đồng bộ dễ dính `503`/`DeadlineExceeded`, mà nên đẩy việc vào **Hàng đợi (RabbitMQ — Bài 6)** để worker xử lý nền bền vững.
