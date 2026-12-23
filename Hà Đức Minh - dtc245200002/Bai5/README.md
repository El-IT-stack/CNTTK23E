# BÀI 5 - LẬP TRÌNH gRPC

**Sinh viên:** Hà Đức Minh  
**MSSV:** DTC245200002

## 1. Giới thiệu

Bài 5 xây dựng hai ứng dụng sử dụng gRPC:

- **CalcGrpc:** Dịch vụ tính toán sử dụng gRPC.
- **GrpcSubmissionSystem:** Hệ thống nộp bài, sử dụng REST API kết hợp gRPC để chấm bài.

## 2. Cấu trúc thư mục

```text
Bai5/
├── README.md
├── CalcGrpc/
│   ├── CalcGrpc.slnx
│   └── src/
│       ├── CalcGrpcService/
│       └── CalcGrpcClient/
└── GrpcSubmissionSystem/
    ├── GrpcSubmissionSystem.slnx
    └── src/
        ├── Grading.GrpcService/
        ├── Submission.GrpcApi/
        └── Submission.GrpcClient/
```

## 3. Phần CalcGrpc

Các chức năng đã xây dựng:

- Add, Subtract, Multiply, Divide.
- Sqrt: tính căn bậc hai.
- MultiplicationTable: server streaming bảng nhân.
- Countdown: server streaming đếm ngược.

Kiểm thử các trường hợp chia cho 0, căn số âm, deadline và cancellation.

**Địa chỉ server:** `http://localhost:5200`

Chạy server:

```powershell
dotnet run --project .\src\CalcGrpcService --urls http://localhost:5200
```

Chạy client:

```powershell
dotnet run --project .\src\CalcGrpcClient
```

## 4. Phần GrpcSubmissionSystem

### Kiến trúc hệ thống

```text
Client
   |
   | HTTP / REST
   v
Submission.GrpcApi :5000
   |
   | gRPC / Protobuf
   v
Grading.GrpcService :5101
```

Các project:

- `Submission.GrpcApi`: tiếp nhận yêu cầu nộp bài qua REST.
- `Grading.GrpcService`: thực hiện chấm bài qua gRPC.
- `Submission.GrpcClient`: gọi trực tiếp dịch vụ gRPC.
- `grading.proto`: định nghĩa hợp đồng giao tiếp.

### Cách chạy

Terminal 1 - Grading Service:

```powershell
dotnet run --project .\src\Grading.GrpcService --urls http://localhost:5101
```

Terminal 2 - Submission API:

```powershell
dotnet run --project .\src\Submission.GrpcApi --urls http://localhost:5000
```

Terminal 3 - Client:

```powershell
dotnet run --project .\src\Submission.GrpcClient
```

### Các endpoint và RPC

- REST: `POST /api/submissions`
- gRPC: `GradeSubmission`
- gRPC BT1: `GetSubmissionHistory`

### Quy tắc chấm điểm

| Độ dài câu trả lời | Điểm |
|---|---:|
| Từ 80 ký tự | 10 |
| Từ 40 đến dưới 80 | 8 |
| Từ 12 đến dưới 40 | 6 |
| Dưới 12 ký tự | 3 |

## 5. BT1 - GetSubmissionHistory

Đã bổ sung RPC `GetSubmissionHistory` với các message:

- `HistoryRequest`
- `HistoryReply`
- `GradeRecord`

Chức năng:

- Truy vấn lịch sử theo `student_id`.
- Lưu kết quả chấm bài trong `GradingStore`.
- Từ chối `student_id` rỗng bằng `InvalidArgument`.
- Trả về điểm, nhận xét và thời gian chấm bài.

Dữ liệu hiện được lưu trong bộ nhớ, không tồn tại sau khi khởi động lại server.

## 6. Năm câu hỏi thiết kế

**Câu 1: Vì sao dùng REST bên ngoài và gRPC bên trong?**

REST dễ tích hợp với các ứng dụng bên ngoài. gRPC phù hợp giao tiếp nội bộ giữa các dịch vụ nhờ Protobuf và hợp đồng `.proto`.

**Câu 2: Vì sao GradeSubmission dùng Unary RPC?**

Một yêu cầu chấm bài gửi một request và nhận một response chứa kết quả chấm, nên Unary RPC phù hợp.

**Câu 3: Vì sao cần file grading.proto?**

File `.proto` định nghĩa service, RPC, request và response để client và server sử dụng chung hợp đồng giao tiếp.

**Câu 4: Vì sao cần deadline và xử lý HTTP 503?**

Deadline giới hạn thời gian chờ dịch vụ chấm bài. Nếu dịch vụ không phản hồi hoặc không kết nối được, REST API trả về HTTP 503.

**Câu 5: Vì sao sử dụng GrpcChannel và Dependency Injection?**

GrpcChannel quản lý kết nối gRPC. Dependency Injection giúp tái sử dụng channel và client, đồng thời quản lý vòng đời dịch vụ.

## 7. So sánh JSON và Protobuf

Kết quả đo được từ `Submission.GrpcClient`:

| Dữ liệu | JSON | Protobuf |
|---|---:|---:|
| Request | 134 bytes | 79 bytes |
| Reply | 127 bytes | 84 bytes |
| Tổng | 261 bytes | 163 bytes |

Trong lần đo này, Protobuf nhỏ hơn JSON khoảng 37,5%.

Kích thước Protobuf được tính bằng kích thước message cộng 5 byte khung gRPC. Đây là phép đo payload mẫu, không phải tổng lưu lượng mạng thực tế.

## 8. Kiểm thử và xử lý lỗi

| Trường hợp | Kết quả |
|---|---|
| Grading Service hoạt động | Chấm bài thành công |
| Dừng Grading Service | HTTP 503 |
| Đổi GradingUrl sang cổng 5999 | HTTP 503 |
| Thiếu answerText | Xử lý chuỗi rỗng, điểm 3 |
| GET `/api/submissions` | HTTP 405 |
| Truy vấn lịch sử SV001 | Trả về lịch sử |
| student_id rỗng | InvalidArgument |

## 9. Công nghệ sử dụng

- C#
- .NET 10
- ASP.NET Core Minimal API
- gRPC
- Protocol Buffers
- Grpc.AspNetCore
- Grpc.Net.Client
- Google.Protobuf
- Grpc.Tools

## 10. Build

Tại thư mục `CalcGrpc`:

```powershell
dotnet build .\CalcGrpc.slnx
```

Tại thư mục `GrpcSubmissionSystem`:

```powershell
dotnet build .\GrpcSubmissionSystem.slnx
```

---

**Sinh viên thực hiện: Hà Đức Minh - DTC245200002**
