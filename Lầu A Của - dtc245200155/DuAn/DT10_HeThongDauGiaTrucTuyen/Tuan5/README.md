# Bài 5: Giao tiếp dịch vụ nội bộ với gRPC và Protobuf (Tuần 5)

## 1. Giới thiệu Bài 5

- **Sinh viên thực hiện:** Lầu A Của
- **Mã sinh viên:** DTC245200155
- **Lớp:** CNTTK23E
- **Học phần:** Phát triển ứng dụng phân tán
- **Đề tài nhóm/cá nhân:** DT10 – Hệ thống đấu giá trực tuyến (`DT10_HeThongDauGiaTrucTuyen`)
- **Nội dung Tuần 5:** Thực hành **gRPC** và **Protocol Buffers (Protobuf)** trên .NET 10 qua 2 hệ thống:
  1. **`CalcGrpc`:** Ôn tập Unary RPC (4 phép toán `+`, `-`, `*`, `/`), xử lý lỗi `RpcException` (`InvalidArgument`), `Deadline`, `Cancellation` và `Server Streaming` (`MultiplicationTable`).
  2. **`GrpcSubmissionSystem` (EduSubmit gRPC):** Triển khai kiến trúc phân tán giữa `Submission.GrpcApi` (REST bên ngoài cổng `5000`) và `Grading.GrpcService` (gRPC nội bộ cổng `5101`), kèm `Submission.GrpcClient` gọi trực tiếp gRPC, đo dung lượng JSON vs Protobuf và bài tập mở rộng **BT1 (`GetSubmissionHistory`)**.
- **Nhánh Git thực hiện:** `duan-tuan5-dtc245200155`

---

## 2. Mục tiêu thực hành

1. Xây dựng hợp đồng `.proto` (`calculator.proto` và `grading.proto`), cấu hình sinh mã tự động phía Server (`GrpcServices="Server"`) và Client (`GrpcServices="Client"`).
2. Phân biệt rạch ròi vai trò **API bên ngoài (REST/JSON)** và **API nội bộ (gRPC/Protobuf over HTTP/2)**.
3. Thực hành đăng ký `GrpcChannel` và `GradingServiceClient` qua Dependency Injection (`AddSingleton`) để tái sử dụng kết nối HTTP/2.
4. Xử lý đúng các mã lỗi chuẩn gRPC (`InvalidArgument`, `DeadlineExceeded`, `Cancelled`, `Unavailable`) và ánh xạ sang HTTP `503 Service Unavailable` ở tầng API Gateway.
5. Đo kích thước payload thực tế giữa JSON và Protobuf trên cùng dữ liệu, đồng thời triển khai chức năng tra cứu lịch sử `GetSubmissionHistory` (BT1).

---

## 3. Công nghệ sử dụng

- **Ngôn ngữ & Nền tảng:** C# / .NET 10 (`10.0.402`)
- **gRPC Server:** `Grpc.AspNetCore` `2.85.0` (ASP.NET Core Kestrel HTTP/2)
- **gRPC Client & Protobuf:** `Google.Protobuf` `3.36.2`, `Grpc.Net.Client` `2.85.0`, `Grpc.Tools` `2.86.0`
- **Kiểm thử & Công cụ:** PowerShell 5.1, `curl.exe`, `requests.http`, Git

---

## 4. Kiến trúc hệ thống

```text
+--------------------+   REST/JSON (HTTP/1.1)   +--------------------+   gRPC / Protobuf (HTTP/2)   +---------------------+
| REST Client / curl | -----------------------> | Submission.GrpcApi | --------------------------> | Grading.GrpcService |
|  (requests.http)   |   POST /api/submissions  |    (Port 5000)     |   GradeSubmission / History  |     (Port 5101)     |
+--------------------+   GET  /.../history      +--------------------+                              +---------------------+
                                                                                                               ^
+--------------------+                         gRPC / Protobuf (HTTP/2)                                        |
| Submission.Client  | ----------------------------------------------------------------------------------------+
| (Direct gRPC Test) |
+--------------------+
```

---

## 5. Cấu trúc thư mục

```text
Tuan5/
├── .gitignore
├── Directory.Build.props
├── nuget.config
├── README.md
├── CalcGrpc/
│   ├── CalcGrpc.slnx
│   └── src/
│       ├── CalcGrpcService/
│       │   ├── CalcGrpcService.csproj
│       │   ├── CalculatorService.cs
│       │   ├── Program.cs
│       │   ├── Properties/launchSettings.json
│       │   └── Protos/calculator.proto
│       └── CalcGrpcClient/
│           ├── CalcGrpcClient.csproj
│           └── Program.cs
└── GrpcSubmissionSystem/
    ├── .gitignore
    ├── GrpcSubmissionSystem.slnx
    ├── requests.http
    └── src/
        ├── Grading.GrpcService/
        │   ├── Grading.GrpcService.csproj
        │   ├── Program.cs
        │   ├── Properties/launchSettings.json
        │   ├── Protos/grading.proto
        │   └── Services/EduGradingService.cs
        ├── Submission.GrpcApi/
        │   ├── Submission.GrpcApi.csproj
        │   ├── Program.cs
        │   ├── appsettings.json
        │   └── Properties/launchSettings.json
        └── Submission.GrpcClient/
            ├── Submission.GrpcClient.csproj
            └── Program.cs
```

---

## 6. Hướng dẫn cài đặt và Build

Từ thư mục `Tuan5/`:

```powershell
# Build Phần 1: CalcGrpc
dotnet build CalcGrpc/CalcGrpc.slnx --no-restore -m:1

# Build Phần 2: GrpcSubmissionSystem
dotnet build GrpcSubmissionSystem/GrpcSubmissionSystem.slnx --no-restore -m:1
```

---

## 7. Hướng dẫn chạy các Terminal

### A. Chạy `CalcGrpc` (2 Terminal – cổng `5200`)

- **Terminal 1 – `CalcGrpcService`:**
  ```powershell
  cd CalcGrpc/src/CalcGrpcService
  dotnet run --urls http://localhost:5200
  ```
- **Terminal 2 – `CalcGrpcClient`:**
  ```powershell
  cd CalcGrpc/src/CalcGrpcClient
  dotnet run -- http://localhost:5200
  ```

### B. Chạy `GrpcSubmissionSystem` (3 Terminal – cổng `5101` và `5000`)

- **Terminal 1 – `Grading.GrpcService` (cổng `5101`):**
  ```powershell
  cd GrpcSubmissionSystem/src/Grading.GrpcService
  dotnet run --urls http://localhost:5101
  ```
- **Terminal 2 – `Submission.GrpcApi` (cổng `5000`):**
  ```powershell
  cd GrpcSubmissionSystem/src/Submission.GrpcApi
  dotnet run --urls http://localhost:5000
  ```
- **Terminal 3 – Kiểm thử REST API hoặc chạy máy khách gRPC trực tiếp:**
  ```powershell
  # Cách 1: Kiểm thử bằng PowerShell gọi REST API cổng 5000
  Invoke-RestMethod -Uri http://localhost:5000/api/submissions -Method Post -ContentType "application/json" -Body '{"submissionId":1001,"assignmentId":1,"studentId":"DTC245200155","answerText":"Xay dung API voi gRPC va Protobuf dung ki thuat HTTP/2."}'

  # Cách 2: Chạy Submission.GrpcClient gọi trực tiếp cổng 5101
  cd GrpcSubmissionSystem/src/Submission.GrpcClient
  dotnet run -- http://localhost:5101
  ```

---

## 8. Hướng dẫn kiểm thử & kết quả chạy thực tế

### 8.1. Kết quả chạy `CalcGrpc` (`http://localhost:5200`)

- `CalcGrpc.slnx` build thành công (**0 Warning(s), 0 Error(s)**).
- Đầu ra thực tế của `CalcGrpcClient`:
  ```text
  ===== 1. KIEM TRA 4 PHEP TOAN =====
  10 + 5 = 15
  10 - 5 = 5
  10 * 5 = 50
  10 / 2 = 5

  ===== 2. KIEM TRA LOI CHIA CHO 0 =====
  Loi gRPC: InvalidArgument
  Thong bao: Khong the chia cho 0

  ===== 3. KIEM TRA DEADLINE =====
  Loi RPC: DeadlineExceeded
  Thong bao:

  ===== 4. KIEM TRA CANCELLATION =====
  Loi RPC: Cancelled

  ===== 5. SERVER STREAMING: BANG CUU CHUONG 5 =====
  5 x 1 = 5
  ...
  5 x 10 = 50
  ```

### 8.2. Kết quả chạy luồng REST → gRPC (`Submission.GrpcApi` → `Grading.GrpcService`)

- Log trên Terminal 1 (`Grading.GrpcService`):
  ```text
  info: Microsoft.Hosting.Lifetime[14]
        Now listening on: http://localhost:5101
  [Grading] cham bai 1001
  [Grading] cham bai 1002
  [Grading] cham bai 1003
  [Grading] cham bai 1004
  ```
- Kết quả chấm điểm thực tế theo quy tắc `.Trim().Length`:
  - Độ dài `>= 80` ký tự (`#1002`): HTTP `200`, `score: 10`, `grader: "Grading.GrpcService"`.
  - Độ dài `>= 40` ký tự (`#1001`): HTTP `200`, `score: 8`, `grader: "Grading.GrpcService"`.
  - Độ dài `12..39` ký tự (`#1003`): HTTP `200`, `score: 6`.
  - Độ dài `< 12` ký tự (`#1004`): HTTP `200`, `score: 3`.
  - Thiếu `answerText`: HTTP `400`, `{"code":"INVALID_SUBMISSION","message":"answerText khong duoc de trong."}`.
  - JSON sai cú pháp: HTTP `400`, `{"code":"INVALID_JSON","message":"Du lieu JSON khong hop le."}`.
  - Khi tắt `Grading.GrpcService`: HTTP `503`, `{"code":"GRADING_SERVICE_UNAVAILABLE","rpcStatus":"Unavailable","message":"Error connecting to subchannel."}`.

### 8.3. Kết quả BT1 (`GetSubmissionHistory`)

- Khi gọi qua gRPC trực tiếp (`Submission.GrpcClient`) sau `#1001` và qua REST `GET /api/submissions/history` sau `#2002`, hệ thống trả về đầy đủ danh sách các lượt nộp đã chấm (`submissionId`, `assignmentId`, `studentId`, `score`, `feedback`, `grader`, `gradedAt`).

---

## 9. Giải thích 5 câu hỏi thiết kế gRPC

1. **Vì sao hợp đồng `.proto` phải tách thành nguồn dùng chung với `GrpcServices="Server"` và `GrpcServices="Client"`?**
   - File `.proto` đóng vai trò nguồn chân lý (single source of truth) cho cả hai phía. Khi biên dịch, `Grpc.Tools` sinh ra `GradingServiceBase` cho máy chủ kế thừa và `GradingServiceClient` cho máy khách gọi RPC, bảo đảm hai dịch vụ luôn khớp kiểu dữ liệu và số thứ tự trường (`= 1`, `= 2`...).
2. **Vì sao bắt buộc phải cấu hình `HttpProtocols.Http2` khi chạy gRPC qua `http://` không TLS?**
   - gRPC sử dụng các frame nhị phân và multiplexing của HTTP/2. Trên địa chỉ `http://` thuần (h2c – cleartext), Kestrel mặc định chọn HTTP/1.1 nếu không cấu hình rõ `HttpProtocols.Http2`, dẫn đến lỗi đàm phán giao thức khi client gửi frame gRPC.
3. **Vì sao cần bắt `RpcException` ở cả `Submission.GrpcApi` và `Submission.GrpcClient`?**
   - Mọi lỗi từ phía gRPC (chia cho 0 → `InvalidArgument`, hết thời hạn → `DeadlineExceeded`, mất dịch vụ chấm → `Unavailable`) đều đi qua `RpcException`. Ở Web API Gateway, bắt `RpcException` giúp trả về HTTP `503 Service Unavailable` có ngữ nghĩa rõ ràng thay vì sập với lỗi `500` mơ hồ.
4. **Vì sao `Submission.GrpcApi` kiểm tra `answerText` và JSON hợp lệ trước khi gọi `GradeSubmissionAsync`?**
   - Xác thực sớm ngay tại biên REST (fail-fast) giúp loại bỏ request rác, giảm tải mạng HTTP/2 nội bộ và tách biệt lỗi phía người dùng (`400 Bad Request`) với lỗi kết nối dịch vụ nội bộ (`503`).
5. **Trong `.proto`, vì sao tên trường đánh số (`= 1`, `= 2`, ...) quan trọng hơn tên biến?**
   - Protobuf khi truyền trên dây mạng không gửi tên trường bằng chữ mà chỉ gửi **field tag (số thứ tự + wire type)**. Nhờ vậy dữ liệu nhỏ gọn hơn đáng kể và hỗ trợ tương thích ngược nếu giữ nguyên số thứ tự trường.

---

## 10. Vì sao cần `Grading.GrpcService` và `Submission.GrpcApi`?

- **Tách trách nhiệm (Separation of Concerns):** `Submission.GrpcApi` đảm nhận tiếp nhận yêu cầu từ client bên ngoài (REST/JSON, xác thực HTTP, format JSON). `Grading.GrpcService` đảm nhận nghiệp vụ chấm bài độc lập, có thể mở rộng nhiều instance hoặc nâng cấp quy tắc chấm điểm mà không sửa mã phía REST Gateway.

---

## 11. Vì sao `Submission.GrpcApi` là Web API nhưng đồng thời là gRPC Client?

- Đối với người dùng cuối / trình duyệt / Postman, `Submission.GrpcApi` đóng vai trò **Web API Server** lắng nghe HTTP REST ở cổng `5000`.
- Đối với dịch vụ chấm điểm nội bộ, `Submission.GrpcApi` đóng vai trò **gRPC Client** sử dụng `GradingServiceClient` gọi sang `Grading.GrpcService` ở cổng `5101`. Đây là mô hình **API Gateway / Backend-for-Frontend** rất phổ biến trong kiến trúc microservices.

---

## 12. Vì sao dùng `GrpcChannel` dùng chung (`AddSingleton`)?

- Một `GrpcChannel` duy nhất quản lý kết nối HTTP/2 dài hạn với khả năng **multiplexing** (nhiều lời gọi RPC đồng thời trên cùng một kết nối TCP) và connection pooling.
- Nếu tạo mới `GrpcChannel` cho từng HTTP request, hệ thống sẽ phải liên tục bắt tay TCP mới, gây rò rỉ socket/tài nguyên và mất lợi thế hiệu năng của HTTP/2.

---

## 13. So sánh JSON và Protobuf (số liệu đo thực tế)

Kết quả đo trực tiếp từ `Submission.GrpcClient` trên cùng bản ghi `#1001` (`studentId: "DTC245200155"`, `answerText: "Xay dung API voi gRPC va Protobuf dung ki thuat HTTP/2 va ma hoa nhi phan."`):

| Thành phần đo | JSON (UTF-8) | Protobuf (`ToByteArray`) | Mức chênh lệch |
|---|---:|---:|---|
| Yêu cầu (`GradeSubmissionRequest`) | **155 byte** | **95 byte** | Nhỏ hơn 60 byte |
| Phản hồi (`GradeSubmissionReply`) | **114 byte** | **66 byte** | Nhỏ hơn 48 byte |
| **Tổng cộng** | **269 byte** | **161 byte** | **Tiết kiệm 40,1%** |

*(Đối chiếu với mẫu tài liệu tham khảo: Yêu cầu 134 vs 79 byte; Phản hồi 127 vs 84 byte; Tổng 261 vs 163 byte).*

- **Vì sao Protobuf nhỏ hơn JSON?** Protobuf mã hóa nhị phân, bỏ toàn bộ tên khóa lặp lại (`"submissionId"`, `"answerText"`...), bỏ dấu ngoặc kép, dấu phẩy và mã hóa số nguyên dạng **Varint** thay vì chuỗi ký tự ASCII.
- **Vì sao tính cả header HTTP/2 thì chênh lệch phần trăm giảm?** Mỗi gói tin HTTP/2 vẫn mang khung giao thức (frame header, `:path`, `content-type: application/grpc`, `grpc-status`). Phần chi phí cố định (overhead) của tầng giao vận này cộng vào cả hai giao thức nên khi tính tổng kích thước gói tin trên dây mạng (đặc biệt với payload nhỏ), tỷ lệ phần trăm chênh lệch sẽ thấp hơn so với chỉ so phần thân payload; tuy nhiên HTTP/2 sử dụng cơ chế nén **HPACK** giúp giảm đáng kể header qua các request lặp lại.

---

## 14. Giải thích API bên ngoài và API nội bộ

- **API bên ngoài (`Submission.GrpcApi` – REST/JSON):** Hướng tới client đa nền tảng (trình duyệt, mobile, `curl`), dễ đọc, dễ debug bằng `requests.http`, dùng chuẩn HTTP status code (`200`, `400`, `415`, `503`).
- **API nội bộ (`Grading.GrpcService` – gRPC/Protobuf):** Giao tiếp service-to-service trong mạng nội bộ cần hiệu năng cao, hợp đồng chặt chẽ bằng `.proto`, kích thước nhị phân gọn và hỗ trợ streaming/deadline.

---

## 15. Bảng kết quả phá thử

| STT | Thao tác phá thử | Dự đoán | Kết quả thực tế ghi nhận | Giải thích |
|---|---|---|---|---|
| 1 | Thay đổi `submissionId` (`1001`, `1002`, `2002`) | Server chấm đúng ID tương ứng và lưu đủ vào lịch sử BT1 | Log in `[Grading] cham bai 1001`, `1002`, `2002`; REST trả đúng ID và lịch sử ghi nhận đủ | `GradeSubmissionRequest.SubmissionId` được truyền xuyên suốt từ REST → Protobuf → Reply |
| 2 | Tắt `Grading.GrpcService` rồi gọi REST `POST /api/submissions` | `Submission.GrpcApi` bắt `RpcException` và trả `503` | HTTP `503`: `{"code":"GRADING_SERVICE_UNAVAILABLE","rpcStatus":"Unavailable","message":"Error connecting to subchannel."}` | Gateway không sập mà chuyển mã `StatusCode.Unavailable` sang HTTP `503` |
| 3 | Chạy `Submission.GrpcClient` khi `Grading.GrpcService` tắt | Bắt `RpcException` với `StatusCode.Unavailable` | In `Loi gRPC (Unavailable): Error connecting to subchannel.` và thoát an toàn | Client xử lý ngoại lệ mạng gRPC qua `catch (RpcException)` |
| 4 | Trường hợp thiếu cấu hình `HttpProtocols.Http2` trên cổng HTTP thuần (`5101`) | gRPC client không thể thiết lập kênh h2c | Nếu bỏ `HttpProtocols.Http2`, Kestrel mặc định mở HTTP/1.1 trên `http://` nên kênh gRPC lỗi giao thức HTTP/2 (do đó `Program.cs` bắt buộc cấu hình `HttpProtocols.Http2`) | gRPC bắt buộc HTTP/2; trên `http://` không TLS phải cấu hình rõ `HttpProtocols.Http2` |
| 5 | Gọi gRPC với `deadline: DateTime.UtcNow.AddMilliseconds(-1)` | Hết hạn trước khi xử lý xong, ném `DeadlineExceeded` | Cả `CalcGrpcClient` và `Submission.GrpcClient` đều bắt `Loi RPC mong doi: DeadlineExceeded` | Cơ chế deadline của gRPC giúp client không chờ vô hạn khi dịch vụ chậm |

---

## 16. Kết luận

Hệ thống Tuần 5 đã triển khai đầy đủ cả hai phần `CalcGrpc` (4 phép toán, xử lý lỗi chia cho 0, Deadline, Cancellation, Server Streaming) và `GrpcSubmissionSystem` (REST Gateway cổng `5000`, gRPC Service HTTP/2 cổng `5101`, `GrpcChannel` DI Singleton, `Submission.GrpcClient` đo byte JSON vs Protobuf tiết kiệm **40,1%**, và **BT1 `GetSubmissionHistory`**). Toàn bộ 2 solution build sạch với 0 lỗi, 0 cảnh báo và đã được kiểm thử thực tế trên tất cả các ca `requests.http`.
