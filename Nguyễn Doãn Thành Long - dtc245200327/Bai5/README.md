# BÀI 5: GIAO TIẾP GIỮA CÁC DỊCH VỤ VỚI gRPC

## 1. Thông tin sinh viên

- **Họ và tên:** Nguyễn Doãn Thành Long
- **Mã số sinh viên (MSSV):** `DTC245200327`
- **Lớp:** `CNTTK23E`
- **Môn học:** Phát triển ứng dụng phân tán
- **Ngày thực hiện:** 09/12/2026

---

## 2. Giới thiệu tổng quan

Bài thực hành số 5 tập trung vào cơ chế **giao tiếp nội bộ giữa các dịch vụ bằng gRPC** dựa trên **HTTP/2**, **Protocol Buffers (`.proto`)** và các kiểu gọi **Unary / Server Streaming**, đồng thời tích hợp vào mô hình **API cổng (REST) + Dịch vụ nội bộ (gRPC)** cho hệ thống EduSubmit:

1. **Phần 2 – `CalcGrpc` (Cổng `5200`):** Xây dựng dịch vụ máy tính gRPC (`CalcGrpcService`) và máy khách console (`CalcGrpcClient`) từ hợp đồng duy nhất `calculator.proto`, cài đặt đủ 4 phép toán cơ bản (`Add`, `Subtract`, `Multiply`, `Divide`), streaming (`MultiplicationTable`), xử lý lỗi chuẩn (`RpcException` + `StatusCode`), `deadline`, `CancellationToken`, cùng hai thủ tục luyện tập mở rộng (`Sqrt` và `Countdown`).
2. **Phần 3 – `GrpcSubmissionSystem` (Cổng `5000` & `5101`):** Tách hệ thống nộp bài EduSubmit thành hai dịch vụ giao tiếp qua gRPC:
   - `Submission.GrpcApi` (cổng `5000`): API cổng hướng ra máy khách ngoài bằng **REST/JSON**, đăng ký `GrpcChannel` và `GradingServiceClient` qua DI, đặt `deadline: 3s` và truyền `HttpContext.RequestAborted`, ánh xạ `RpcException` sang HTTP `503`.
   - `Grading.GrpcService` (cổng `5101`, chỉ nói `HTTP/2`): Dịch vụ chấm bài nội bộ cài đặt `GradeSubmission`, **BT1 `GetSubmissionHistory`** (unary trả danh sách `repeated GradeRecord`), và **BT2 `WatchSubmissions`** (server streaming đẩy sự kiện theo từng sinh viên qua `Channel<GradeRecord>`).
   - `Submission.GrpcClient`: Máy khách console gọi trực tiếp `Grading.GrpcService`, kiểm thử **BT1**, **BT2**, đo kích thước gói tin JSON vs Protobuf và thực hiện **BT3** (đo tổng byte TCP thật bằng `SocketsHttpHandler.ConnectCallback` qua 100 lần gọi REST vs gRPC).
   - `notification.proto` (**BT4**): Thiết kế hợp đồng dịch vụ thông báo nội bộ gồm `SendNotification` (unary) và `WatchNotifications` (server streaming) kèm `enum NotificationKind`.

---

## 3. Cấu trúc thư mục `Bai5/`

```text
Bai5/
├── anh/
│   ├── 01-calc-build.png
│   ├── 02-calc-2cuaso.png
│   ├── 03-edusubmit-rest.png
│   ├── 04-edusubmit-client.png
│   ├── 05-requests-get.png
│   ├── 06-requests-hople.png
│   ├── 07-requests-ngan.png
│   ├── 08-requests-thieu-answer.png
│   ├── 09-requests-json-hong.png
│   └── 10-phathu-503.png
├── CalcGrpc/
│   ├── src/
│   │   ├── CalcGrpcService/
│   │   │   ├── Properties/
│   │   │   │   └── launchSettings.json
│   │   │   ├── Protos/
│   │   │   │   └── calculator.proto
│   │   │   ├── Services/
│   │   │   │   └── CalculatorService.cs
│   │   │   ├── appsettings.Development.json
│   │   │   ├── appsettings.json
│   │   │   ├── CalcGrpcService.csproj
│   │   │   └── Program.cs
│   │   └── CalcGrpcClient/
│   │       ├── CalcGrpcClient.csproj
│   │       └── Program.cs
│   ├── .gitignore
│   └── CalcGrpc.slnx
├── GrpcSubmissionSystem/
│   ├── src/
│   │   ├── Grading.GrpcService/
│   │   │   ├── Properties/
│   │   │   │   └── launchSettings.json
│   │   │   ├── Protos/
│   │   │   │   ├── grading.proto
│   │   │   │   └── notification.proto
│   │   │   ├── Services/
│   │   │   │   ├── GradingService.cs
│   │   │   │   └── GradingStore.cs
│   │   │   ├── appsettings.Development.json
│   │   │   ├── appsettings.json
│   │   │   ├── Grading.GrpcService.csproj
│   │   │   └── Program.cs
│   │   ├── Submission.GrpcApi/
│   │   │   ├── Properties/
│   │   │   │   └── launchSettings.json
│   │   │   ├── appsettings.Development.json
│   │   │   ├── appsettings.json
│   │   │   ├── Program.cs
│   │   │   └── Submission.GrpcApi.csproj
│   │   └── Submission.GrpcClient/
│   │       ├── Program.cs
│   │       └── Submission.GrpcClient.csproj
│   ├── .gitignore
│   ├── GrpcSubmissionSystem.slnx
│   └── requests.http
└── README.md
```

---

## 4. Hướng dẫn chạy & Kết quả kiểm thử

### 4.1. Phần 2: `CalcGrpc` (Cổng `5200`)

```powershell
cd CalcGrpc
dotnet build CalcGrpc.slnx

# Terminal 1 - May chu gRPC (HTTP/2 only)
dotnet run --project src/CalcGrpcService --urls http://localhost:5200

# Terminal 2 - May khach console
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

**Kết quả thực tế khi chạy `CalcGrpcClient` kết nối `CalcGrpcService`:**

```text
Da ket noi den CalcGrpcService tai http://localhost:5200.

Add(10, 20) = 30
Subtract(10, 3) = 7
Multiply(7, 8) = 56
Divide(100, 4) = 25
Divide(10, 0) -> Loi RPC: InvalidArgument - Khong the chia cho 0.
Add voi deadline qua khu -> Loi RPC: DeadlineExceeded
Add bi huy -> Loi RPC: Cancelled

Server streaming: bang cuu chuong 7
  nhan dong  1: 7 x 1 = 7
  ...
  nhan dong 10: 7 x 10 = 70

Server streaming: bang cuu chuong 9 (deadline 700 ms, moi dong 200 ms)
  nhan dong  1: 9 x 1 = 9
  nhan dong  2: 9 x 2 = 18
  nhan dong  3: 9 x 3 = 27
  nhan dong  4: 9 x 4 = 36
  -> Loi RPC: DeadlineExceeded sau 4 dong
MultiplicationTable(10) -> Loi RPC: InvalidArgument - So phai tu 1 den 9.

Luyen tap Bai A (Sqrt):
Sqrt(16) = 4
Sqrt(-4) -> Loi RPC: InvalidArgument - So am khong co can bac hai.

Luyen tap Bai B (Countdown tu 5, deadline 2500 ms):
  tick: 5
  tick: 4
  tick: 3
  -> Loi RPC: DeadlineExceeded sau 3 phan tu
```

Phía `CalcGrpcService` ghi nhận log xen kẽ `[Server] da gui dong 1..10`, `[Server] Countdown: 5..3` và tự dừng luồng kèm thông báo `Service method 'MultiplicationTable' canceled.` / `Service method 'Countdown' canceled.` khi `context.CancellationToken` kích hoạt do hết deadline.

**Minh chứng chạy `CalcGrpc`:**

![Build CalcGrpc thành công](anh/01-calc-build.png)

![Hai cửa sổ CalcGrpcService và CalcGrpcClient](anh/02-calc-2cuaso.png)

---

### 4.2. Phần 3: `GrpcSubmissionSystem` (Cổng `5101` & `5000`)

```powershell
cd GrpcSubmissionSystem
dotnet build GrpcSubmissionSystem.slnx

# Terminal 1 - Dich vu cham bai noi bo gRPC
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101

# Terminal 2 - API cong REST nhan bai nop
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000

# Terminal 3 - Gui bai qua REST hoac chay may khach gRPC truc tiep
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101 http://localhost:5000
```

**Kết quả thực tế khi gọi `Submission.GrpcClient` (bao gồm BT1, BT2, BT3):**

```text
=== (1) Goi truc tiep Grading.GrpcService tai http://localhost:5101 ===
GradeSubmission(1001, SV001) -> score=8, grader=Grading.GrpcService
  feedback: Bai nop co cau tra loi ro rang, du thong tin chinh.
GradeSubmission(1003, SV001) -> score=10, grader=Grading.GrpcService

=== (2) So kich thuoc noi dung goi tin (JSON vs Protobuf) ===
Yeu cau : JSON 134 B | Protobuf 79 B (tiet kiem 41.0%)
Phan hoi: JSON 127 B | Protobuf 84 B (tiet kiem 33.9%)
Tong    : JSON 261 B | Protobuf 163 B
Protobuf req (hex): 08E90710011A055356303031223C67525043...

=== (3) BT1 - GetSubmissionHistory ===
Lich su cua SV001: 4 bai
  - bai 1001: 8 diem luc 2026-12-09 09:41:23
  - bai 1002: 10 diem luc 2026-12-09 09:41:23
  - bai 1001: 8 diem luc 2026-12-09 09:41:27
  - bai 1003: 10 diem luc 2026-12-09 09:41:27
student_id rong -> Loi RPC: InvalidArgument - Thieu student_id.

=== (4) BT2 - WatchSubmissions (SV_WATCH) ===
  [luong] bai 2001 cua SV_WATCH: 6 diem luc 2026-12-09 09:41:27
  [luong] bai 2003 cua SV_WATCH: 10 diem luc 2026-12-09 09:41:27
=> luong nhan 2 su kien (chi bai cua SV_WATCH), da huy luong.
```

**Minh chứng chạy `GrpcSubmissionSystem` (REST → gRPC & `Submission.GrpcClient`):**

![Nộp bài qua REST cổng 5000 gọi dịch vụ chấm gRPC](anh/03-edusubmit-rest.png)

![Kết quả Submission.GrpcClient gồm đo JSON/Protobuf và BT1-BT3](anh/04-edusubmit-client.png)

---

### 4.3. Tổng hợp các ca kiểm thử REST trong `requests.http` (Cổng `5000`)

| Ca | Kịch bản kiểm thử | Phương thức & Đường dẫn | Mã HTTP thực tế | Nội dung / Ghi chú |
|---|---|---|---|---|
| **1** | Kiểm tra trạng thái API cổng | `GET /` | `200 OK` | `Submission.GrpcApi dang chay. POST /api/submissions -> gRPC http://localhost:5101` |
| **2** | Nộp bài hợp lệ (60 ký tự) | `POST /api/submissions` | `200 OK` | `submissionId: 1001`, `score: 8`, `grader: "Grading.GrpcService"` |
| **3** | Nộp bài câu trả lời dài (>= 80 ký tự) | `POST /api/submissions` | `200 OK` | `submissionId: 1002`, `score: 10`, `grader: "Grading.GrpcService"` |
| **4** | Nộp bài câu trả lời ngắn (`"ok"`) | `POST /api/submissions` | `200 OK` | `submissionId: 1003`, `score: 3`, `feedback` yêu cầu bổ sung lập luận |
| **5** | Thiếu trường `answerText` | `POST /api/submissions` | `400 Bad Request` | Đã sửa lỗi `500 ArgumentNullException` của giáo trình; trả `ProblemDetails` báo `"Thieu truong answerText."` |
| **6** | Thiếu `studentId` | `POST /api/submissions` | `400 Bad Request` | Trả `ProblemDetails` báo `"Thieu truong studentId."` |
| **7** | JSON hỏng cú pháp | `POST /api/submissions` | `400 Bad Request` | ASP.NET Core từ chối thân JSON không hợp lệ |
| **8** | Sai `Content-Type` (`text/plain`) | `POST /api/submissions` | `415 Unsupported Media Type` | Chỉ nhận `application/json` |
| **9** | Sai phương thức HTTP | `GET /api/submissions` | `405 Method Not Allowed` | Chỉ hỗ trợ `POST` cho endpoint nộp bài |
| **10** | Xem lịch sử qua REST (BT1) | `GET /api/submissions/history/SV001` | `200 OK` | API cổng gọi `GetSubmissionHistoryAsync` trả về danh sách `records` |
| **11** | Chấm điểm trực tiếp qua REST (BT3) | `POST /api/grading` | `200 OK` | Trả `score: 8`, `grader: "Submission.GrpcApi.Rest"` |
| **12** | Tắt `Grading.GrpcService` (`:5101`) | `POST /api/submissions` | `503 Service Unavailable` | `title: "Dich vu cham bai khong phan hoi"`, `detail: "gRPC DeadlineExceeded: "` |

**Minh chứng kết quả chạy `requests.http` (REST Client):**

| Ca 1 (`GET / -> 200`) | Ca 2 (Bài hợp lệ `-> 200`, 8 điểm) |
|---|---|
| ![Ca 1 GET trang chủ](anh/05-requests-get.png) | ![Ca 2 nộp bài hợp lệ](anh/06-requests-hople.png) |

| Ca 4 (Câu trả lời ngắn `-> 200`, 3 điểm) | Ca 5 (Thiếu `answerText -> 400`) |
|---|---|
| ![Ca 4 câu trả lời ngắn](anh/07-requests-ngan.png) | ![Ca 5 thiếu answerText](anh/08-requests-thieu-answer.png) |

**Ca 7 (`POST /api/submissions` JSON hỏng -> `400 Bad Request`):**

![Ca 7 JSON hỏng](anh/09-requests-json-hong.png)

---

## 5. Giải thích thiết kế và đo lường (Tiêu chí Giải thích)

### 5.1. Năm câu hỏi thiết kế gRPC cho EduSubmit

1. **Ranh giới (Boundary):**
   `Submission.GrpcApi` đứng ở biên ngoài tiếp nhận yêu cầu REST/JSON từ trình duyệt, ứng dụng di động hoặc `requests.http` tại cổng `5000`. Phía sau tường lửa, `Submission.GrpcApi` gọi đồng bộ tới dịch vụ nội bộ `Grading.GrpcService` ở cổng `5101` qua gRPC/Protobuf. Do người nộp bài cần nhận ngay điểm số và nhận xét trong phản hồi HTTP nên lời gọi nội bộ dùng mô hình **RPC đồng bộ** (`await`).
2. **Thủ tục (Procedures):**
   Hợp đồng `grading.proto` trong package `edusubmit.grading` thiết kế các thủ tục theo dạng **động từ**:
   - `GradeSubmission` (unary: 1 yêu cầu -> 1 kết quả chấm) cho chức năng chấm bài chính.
   - `GetSubmissionHistory` (unary, BT1) lấy danh sách các bài đã chấm của một sinh viên.
   - `WatchSubmissions` (server streaming, BT2) cho phép máy khách đăng ký một lần rồi nhận luồng sự kiện mỗi khi sinh viên đó có bài mới được chấm xong.
3. **Thông điệp (Messages & Số thứ tự trường):**
   - Vào (`GradeSubmissionRequest`): `submission_id = 1` (`int32`), `assignment_id = 2` (`int32`), `student_id = 3` (`string`), `answer_text = 4` (`string`).
   - Ra (`GradeSubmissionReply`): `submission_id = 1` (`int32`), `score = 2` (`int32`), `feedback = 3` (`string`), `grader = 4` (`string`).
   - Mở rộng BT1/BT2: `HistoryRequest` (`student_id = 1`), `HistoryReply` (`student_id = 1`, `repeated GradeRecord records = 2`), `WatchRequest` (`student_id = 1`), và `GradeRecord` (`submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `score = 4`, `feedback = 5`, `graded_at = 6`).
   - Số thứ tự trường là định danh nhị phân đi trên dây; không được đổi số sau khi hợp đồng đã được hai phía dùng.
4. **Lỗi và thời gian (Errors, Deadline & Hủy):**
   - Mọi lời gọi từ `Submission.GrpcApi` sang `Grading.GrpcService` đều gắn `deadline: DateTime.UtcNow.AddSeconds(3)` và truyền `cancellationToken: httpContext.RequestAborted` để dừng xử lý ngay nếu quá 3 giây hoặc người dùng đóng kết nối.
   - Lỗi dữ liệu nghiệp vụ phía gRPC (`student_id` rỗng, chia cho 0, bảng cửu chương ngoài `[1..9]`) ném `RpcException` với `StatusCode.InvalidArgument`.
   - Khi dịch vụ chấm nội bộ chết hoặc quá hạn, `Submission.GrpcApi` bắt `RpcException` và trả HTTP `503 Service Unavailable` kèm thông điệp rõ ràng, không để lọt lỗi `500` ra ngoài.
5. **Kết nối & Hợp đồng dùng chung (Connectivity):**
   - Địa chỉ `GradingUrl` (`http://localhost:5101`) được cấu hình trong `appsettings.json` của `Submission.GrpcApi`, không viết cứng địa chỉ nội bộ trong mã nguồn.
   - `Submission.GrpcApi` đăng ký `GrpcChannel` và `GradingService.GradingServiceClient` dạng `Singleton` trong DI container để tái sử dụng một kết nối HTTP/2 đa luồng cho toàn ứng dụng.
   - Tệp hợp đồng gốc `grading.proto` nằm tại `Grading.GrpcService/Protos/grading.proto`; cả `Submission.GrpcApi` và `Submission.GrpcClient` đều trỏ trực tiếp tới tệp này qua đường dẫn tương đối `..\Grading.GrpcService\Protos\grading.proto`.

### 5.2. Vì sao dùng `GrpcServices="Server"` và `GrpcServices="Client"`?

Khi biên dịch (`dotnet build`), gói `Grpc.Tools` chạy trình biên dịch `protoc` cùng plugin C# trên tệp `.proto` và sinh mã nguồn tự động vào thư mục `obj/` (không chỉnh sửa trực tiếp, không đưa vào Git):

- **`GrpcServices="Server"`** (khai báo trong `CalcGrpcService.csproj` và `Grading.GrpcService.csproj`): sinh các lớp thông điệp (`...Request`, `...Reply`) cùng lớp cơ sở trừu tượng phía máy chủ (`Calculator.CalculatorBase`, `GradingService.GradingServiceBase`). Lớp dịch vụ chỉ cần kế thừa và `override` các phương thức nghiệp vụ; nếu hợp đồng `.proto` đổi tên `rpc` mà dịch vụ chưa sửa theo sẽ lỗi ngay lúc biên dịch (`CS0115`).
- **`GrpcServices="Client"`** (khai báo trong `CalcGrpcClient.csproj`, `Submission.GrpcApi.csproj`, `Submission.GrpcClient.csproj`): không sinh lớp `...Base`, mà sinh các lớp thông điệp cùng lớp đại diện phía gọi (`Calculator.CalculatorClient`, `GradingService.GradingServiceClient`) dùng với `GrpcChannel`.
- **Điểm đặc biệt ở `Submission.GrpcApi`:** Dù là một ASP.NET Core Web API (`Microsoft.NET.Sdk.Web`), `Submission.GrpcApi` lại cài bộ gói máy khách (`Google.Protobuf`, `Grpc.Net.Client`, `Grpc.Tools`) và khai báo `GrpcServices="Client"` vì ở ranh giới nội bộ nó đóng vai trò **máy khách gRPC** gọi sang `Grading.GrpcService`.

### 5.3. Phân biệt API hướng máy khách (bên ngoài) và API nội bộ (bên trong)

| Tiêu chí | API hướng máy khách (`Submission.GrpcApi`, `:5000`) | API nội bộ (`Grading.GrpcService`, `:5101`) |
|---|---|---|
| **Mục đích** | Phục vụ trình duyệt, mobile, curl, `requests.http` ở cửa trước | Giao tiếp trực tiếp giữa các dịch vụ phía sau tường lửa |
| **Công nghệ & định dạng** | REST + JSON (văn bản, người đọc được) | gRPC + Protocol Buffers (nhị phân, gọn nhẹ) |
| **Giao thức** | HTTP/1.1 hoặc HTTP/2 | Bắt buộc HTTP/2 (multiplexing nhiều luồng trên 1 kết nối TCP) |
| **Kiểm tra kiểu** | Kiểm tra khi chạy (runtime) lúc đọc JSON | Kiểm tra lúc biên dịch (compile-time) từ mã sinh `.proto` |
| **Truy cập từ trình duyệt** | Gọi trực tiếp được | Không gọi trực tiếp được (trình duyệt gửi HTTP/1.1 bị Kestrel trả `400 HTTP/2 only`) |

### 5.4. Số đo JSON vs Protobuf và giải thích (BT3)

#### a) So sánh kích thước nội dung một lời gọi (`GradeSubmission`)

Với cùng một bài nộp (`submissionId = 1001`, `assignmentId = 1`, `studentId = "SV001"`, `answerText` dài 60 ký tự):

| Thành phần | REST / JSON | gRPC / Protobuf (+ 5 byte khung gRPC) | Chênh lệch |
|---|---|---|---|
| **Yêu cầu (`Request`)** | `134 B` | `79 B` (`74 B` payload + `5 B` khung) | Nhỏ hơn **41.0%** (`59.0%` kích thước JSON) |
| **Phản hồi (`Reply`)** | `127 B` | `84 B` (`79 B` payload + `5 B` khung) | Nhỏ hơn **33.9%** (`66.1%` kích thước JSON) |
| **Tổng nội dung 1 lượt** | `261 B` | `163 B` | Nhỏ hơn **37.5%** |

#### b) Đo 100 lần gọi thực tế trên socket TCP (`StudentId = "BENCH"`, chạy 3 lần)

Đo bằng `SocketsHttpHandler.ConnectCallback` bọc `NetworkStream` qua `CountingStream` (sau 1 lượt warm-up kết nối):

| Lần đo | REST (`POST :5000/api/grading`) | gRPC (`:5101/edusubmit.grading.GradingService/GradeSubmission`) | Tỷ lệ byte `gRPC / REST` |
|---|---|---|---|
| **Lần 1** | Gửi `25 400 B`, Nhận `29 000 B`, Tổng **`54 400 B`** (`29 ms`) | Gửi `32 390 B`, Nhận `11 651 B`, Tổng **`44 041 B`** (`36 ms`) | **81.0%** |
| **Lần 2** | Gửi `25 400 B`, Nhận `29 000 B`, Tổng **`54 400 B`** (`25 ms`) | Gửi `32 390 B`, Nhận `11 651 B`, Tổng **`44 041 B`** (`33 ms`) | **81.0%** |
| **Lần 3** | Gửi `25 400 B`, Nhận `29 000 B`, Tổng **`54 400 B`** (`16 ms`) | Gửi `32 390 B`, Nhận `11 651 B`, Tổng **`44 041 B`** (`23 ms`) | **81.0%** |

- **Giải thích nguyên nhân:**
  1. Ở mức nội dung thông điệp đơn lẻ, Protobuf **không gửi tên trường** mà chỉ gửi số thứ tự trường + giá trị (`08 E9 07 10 01 1A 05 ...`), nên tiết kiệm tới ~41% ở thông điệp yêu cầu.
  2. Khi đo tổng lưu lượng TCP cho 100 lần gọi, HTTP/2 frame header, HPACK, `SETTINGS`/ack và 5 byte khung gRPC mỗi tin làm khoảng cách thu hẹp lại còn **81.0%** (`44 041 B` so với `54 400 B`). Lưu ý chiều gửi của gRPC nhỉnh hơn phần header khung/trailer nhỏ, trong khi chiều nhận nhỏ hơn rõ rệt (`11 651 B` so với `29 000 B` của HTTP/1.1 JSON + response headers).
  3. Về thời gian trên cùng máy (`localhost`), gRPC (`23–36 ms`) **không nhanh hơn** REST (`16–29 ms`) vì gói tin quá nhỏ (~100 B) và không có độ trễ mạng thật; lợi thế tốc độ của gRPC chỉ thể hiện rõ khi truyền qua mạng thật, thông điệp lớn, gọi song song nhiều luồng trên 1 kết nối hoặc streaming.

### 5.5. BT4 – Hợp đồng `notification.proto`

Tệp [notification.proto](GrpcSubmissionSystem/src/Grading.GrpcService/Protos/notification.proto) định nghĩa:
- `rpc SendNotification (SendNotificationRequest) returns (SendNotificationReply)`: chọn **Unary** vì bên gửi cần một xác nhận ngắn gọn (`notification_id`, `accepted`) biết hệ thống đã tiếp nhận thông báo.
- `rpc WatchNotifications (WatchNotificationsRequest) returns (stream Notification)`: chọn **Server streaming** vì máy khách đăng ký theo dõi một lần theo `student_id` và nhận nhiều thông báo đẩy xuống liên tục theo thời gian.
- `enum NotificationKind`: luôn đặt phần tử đầu tiên `NOTIFICATION_KIND_UNSPECIFIED = 0` đúng chuẩn `proto3` để các máy khách cũ không truyền trường này vẫn có giá trị mặc định an toàn.

### 5.6. Khắc phục lỗi giáo trình: JSON thiếu trường `answerText`

- **Nguyên nhân lỗi gốc:** Nếu DTO nhận JSON cho phép `AnswerText` nhận `null` khi client bỏ sót trường `answerText`, `System.Text.Json` gán `null` cho chuỗi C#. Khi tạo `new GradeSubmissionRequest { AnswerText = submission.AnswerText }`, thư viện `Google.Protobuf` ném `ArgumentNullException` (làm API trả `500 Internal Server Error`) vì kiểu `string` trong `proto3` không cho phép `null`.
- **Cách khắc phục trong `Submission.GrpcApi`:**
  1. Khai báo `SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText)` để bắt rõ trường hợp thiếu trường ở biên REST và trả về **`400 Bad Request`** (`ProblemDetails: "Thieu truong answerText."`) thay vì sập `500`.
  2. Phòng vệ bổ sung `AnswerText = submission.AnswerText ?? ""` trước khi đóng gói vào `GradeSubmissionRequest`.

---

## 6. Thực nghiệm Phá thử (Tiêu chí Phá thử)

> Các cột **"Dự đoán"** được xác định trước khi chạy dựa trên cơ chế của HTTP/2, `.proto` và Kestrel; cột **"Kết quả thật"** ghi lại đúng đầu ra quan sát được khi chạy thực tế trên máy.

| STT | Thao tác phá thử | Dự đoán trước khi chạy | Kết quả thật quan sát được | Giải thích |
|---|---|---|---|---|
| **1** | Gửi HTTP/1.1 `GET http://localhost:5200/` và `http://localhost:5101/` (giống trình duyệt mở trực tiếp) | Máy chủ gRPC chỉ cấu hình `Protocols = Http2` nên sẽ từ chối với mã `400` | Trả về HTTP **`400`**: `An HTTP/1.x request was sent to an HTTP/2 only endpoint.` | Cả `CalcGrpcService` và `Grading.GrpcService` đều ép Kestrel chạy HTTP/2 không TLS nên không phục vụ HTTP/1.1 từ trình duyệt |
| **2** | Tắt `CalcGrpcService` (`:5200`) rồi chạy `CalcGrpcClient` | Máy khách không mở được kết nối TCP và ném `RpcException` mã `Unavailable` | `Unhandled exception. Grpc.Core.RpcException: Status(StatusCode="Unavailable", Detail="Error connecting to subchannel.")` (`SocketException 10061`) | Không có máy chủ lắng nghe ở cổng `5200`, tầng gRPC client báo `Unavailable` tương đương `503` |
| **3** | Gọi `Divide(10, 0)` và `MultiplicationTable(Number = 10)` trên `CalcGrpc` | Máy chủ kiểm tra dữ liệu đầu vào và ném `InvalidArgument` kèm thông điệp chi tiết | `Divide(10, 0) -> Loi RPC: InvalidArgument - Khong the chia cho 0.` và `MultiplicationTable(10) -> Loi RPC: InvalidArgument - So phai tu 1 den 9.` | `RpcException` truyền nguyên `StatusCode` và `Status.Detail` qua trailer HTTP/2 về máy khách |
| **4** | Gọi `MultiplicationTable(9, DelayMs = 200)` với `deadline = 700 ms` | Chỉ nhận được tối đa 4 dòng đầu (~0, 200, 400, 600 ms) rồi bị cắt bởi `DeadlineExceeded` | Client nhận đúng 4 dòng rồi báo `-> Loi RPC: DeadlineExceeded sau 4 dong`; Server log `Service method 'MultiplicationTable' canceled.` | Deadline lan truyền sang `context.CancellationToken` giúp `Task.Delay` bên server tự hủy đúng hạn, tránh chạy dư |
| **5** | Tắt `Grading.GrpcService` (`:5101`), giữ `Submission.GrpcApi` (`:5000`), gửi `POST /api/submissions` | `Submission.GrpcApi` bắt `RpcException` (`Unavailable` hoặc `DeadlineExceeded` sau hạn 3s) và đổi thành HTTP `503` | Trả về HTTP **`503`**: `{"title":"Dich vu cham bai khong phan hoi","status":503,"detail":"gRPC DeadlineExceeded: "}` | Trên Windows `localhost` thử kết nối song song `::1` và `127.0.0.1`, quá hạn 3s trước khi hết retry nên phát `DeadlineExceeded`; API cổng vẫn bắt `RpcException` và trả `503` chuẩn |
| **6** | Gửi `POST /api/submissions` thiếu `answerText` (sau khi sửa lỗi code giáo trình) | Thay vì lỗi `500 ArgumentNullException`, API cổng chặn trước và trả `400 Bad Request` | Trả về HTTP **`400`**: `{"title":"Du lieu khong hop le","status":400,"detail":"Thieu truong answerText."}` | Biên REST kiểm tra dữ liệu rỗng/null trước khi đóng gói vào chuỗi `proto3` |

**Minh chứng phá thử ca tắt `Grading.GrpcService` (`:5101`) → API cổng trả `503`:**

![Phá thử tắt dịch vụ chấm trả về 503](anh/10-phathu-503.png)

**Lưu ý thêm về hợp đồng `.proto` và gỡ lỗi luồng (BT2):**
- Nếu đổi **số thứ tự** trường ở một phía (ví dụ đảo `a = 2; b = 1`), gRPC **không báo lỗi** mà tính sai âm thầm (`Subtract(10, 3) = -7`) vì chỉ số thứ tự đi trên dây; ngược lại, nếu đổi **tên trường** mà giữ nguyên số thứ tự thì kết quả vẫn đúng.
- Nếu đổi tên `rpc` trong `.proto` mà quên cập nhật lớp dịch vụ, trình biên dịch báo lỗi ngay khi build (`CS0115: no suitable method found to override`).
- Nếu xóa khối `"Kestrel": { "EndpointDefaults": { "Protocols": "Http2" } }` khi chạy `http://` không TLS, máy khách báo lỗi `Internal` kèm `HTTP_1_1_REQUIRED`.
- Khi gỡ lỗi **server streaming (`WatchSubmissions`)** so với unary: unary chỉ có một điểm gửi và một điểm trả, còn streaming phải theo dõi vòng đời mở luồng, kiểm tra lọc đúng `student_id` tại `GradingStore.Subscribe`, đặt breakpoint trong vòng `await foreach` ở phía đọc và xử lý hủy bằng `CancellationToken` khi lỗi hoặc ngắt luồng giữa chừng.
