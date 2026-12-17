# Bài 5: Giao tiếp dịch vụ nội bộ bằng gRPC (.NET 10)

**Sinh viên:** Trần Thị Dung — `dtc245200209`  
**Môn học:** Phát triển ứng dụng phân tán

---

## 1. Cấu trúc thư mục

```text
Bai5/
├─ README.md
├─ CalcGrpc/                       # Phần 2: Thực hành gRPC cơ bản & Server Streaming
│  ├─ CalcGrpc.slnx
│  └─ src/
│     ├─ CalcGrpcService/          # Máy chủ gRPC (HTTP/2, cổng 5200)
│     └─ CalcGrpcClient/           # Máy khách console (Unary, lỗi, deadline, cancel, streaming)
└─ GrpcSubmissionSystem/           # Phần 3: EduSubmit (REST ngoài → gRPC nội bộ + BT1)
   ├─ GrpcSubmissionSystem.slnx
   └─ src/
      ├─ Grading.GrpcService/      # Dịch vụ chấm bài nội bộ qua gRPC (HTTP/2, cổng 5101)
      ├─ Submission.GrpcApi/       # Web API biên nhận REST và gọi gRPC qua DI (cổng 5000)
      └─ Submission.GrpcClient/    # Console gọi gRPC trực tiếp và đo JSON vs Protobuf
```

---

## 2. Phần 2 — CalcGrpc (`calculator.proto`)

### Trả lời câu hỏi kiểm tra Bước 2 (② và ③)
- **Có mấy thủ tục (`rpc`)?** Có **5** thủ tục trong `service Calculator`: `Add`, `Subtract`, `Multiply`, `Divide`, và `MultiplicationTable`.
- **Thủ tục nào là streaming?** `MultiplicationTable` là **server streaming** (`returns (stream TableRow)`): máy khách gửi 1 yêu cầu, máy chủ trả dần 10 dòng bảng cửu chương theo thời gian.
- **`CalcRequest` có mấy trường?** Có **2** trường kiểu `double`: `a = 1` và `b = 2`.

### Hướng dẫn chạy
```powershell
# Terminal 1 - Máy chủ (cổng 5200)
cd CalcGrpc
dotnet run --project src/CalcGrpcService --urls http://localhost:5200

# Terminal 2 - Máy khách
cd CalcGrpc
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

### Kết quả kiểm chứng
- Unary: `Add(10, 20) = 30`, `Subtract(15, 5) = 10`, `Multiply(7, 8) = 56`, `Divide(100, 4) = 25`.
- Chống treo (Bước 7):
  - `Divide(10, 0)` → `RpcException`: `InvalidArgument - Khong the chia cho 0.`
  - `Add` với deadline quá khứ → `DeadlineExceeded`
  - `Add` với `CancellationToken` đã hủy → `Cancelled`
- Server streaming (Bước 8):
  - Bảng cửu chương 7 (delay 200 ms): nhận đủ 10 dòng, máy chủ in `[Server] da gui dong 1..10` xen kẽ.
  - Bảng cửu chương 9 (delay 200 ms, deadline 700 ms): nhận được 4 dòng rồi dừng với `DeadlineExceeded`; máy chủ ghi log `Service method 'MultiplicationTable' canceled.`

### Ảnh minh chứng CalcGrpc
![Build CalcGrpc và sinh mã Protobuf](images/01_calcgrpc_build_proto.png)

![Chạy hai tiến trình CalcGrpcService và CalcGrpcClient](images/02_calcgrpc_run_two_terminals.png)

---

## 3. Phần 3 — EduSubmit gRPC (`GrpcSubmissionSystem`)

### 5 câu hỏi thiết kế (Giải thích)
1. **Ranh giới dịch vụ**: `Submission.GrpcApi` đóng vai trò cổng biên nhận yêu cầu REST/JSON từ phía người dùng bên ngoài, sau đó gọi nội bộ sang `Grading.GrpcService` bằng gRPC. Vì sinh viên cần nhận kết quả chấm điểm ngay trong phản hồi nộp bài nên giao tiếp nội bộ sử dụng RPC đồng bộ.
2. **Thủ tục RPC**: Dịch vụ `GradingService` định nghĩa thủ tục unary `GradeSubmission` để chấm một bài nộp, và bổ sung thủ tục unary `GetSubmissionHistory` (BT1) để truy vấn lịch sử các bài đã chấm theo mã sinh viên.
3. **Cấu trúc thông điệp (Protobuf)**:
   - `GradeSubmissionRequest`: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `answer_text = 4`.
   - `GradeSubmissionReply`: `submission_id = 1`, `score = 2`, `feedback = 3`, `grader = 4`.
   - Số thẻ trường (`1..4`) là định danh nhị phân trong Protobuf nên cần giữ cố định để đảm bảo tương thích ngược.
4. **Xử lý lỗi và thời gian chờ**: Mỗi lời gọi gRPC từ `Submission.GrpcApi` đều đặt `deadline = 3 giây`. Khi dịch vụ chấm bị tắt, sai địa chỉ hoặc quá hạn, API bắt `RpcException` và trả về **HTTP 503 Service Unavailable** kèm chi tiết mã trạng thái gRPC thay vì để lỗi `500`.
5. **Kết nối và quản lý hợp đồng**: Tệp `grading.proto` được đặt duy nhất trong `Grading.GrpcService/Protos/`; cả `Submission.GrpcApi` và `Submission.GrpcClient` đều tham chiếu chung tới tệp này với `GrpcServices="Client"`. Địa chỉ `http://localhost:5101` được cấu hình qua khóa `GradingUrl` trong `appsettings.json`, và `GrpcChannel` cùng `GradingServiceClient` được đăng ký `AddSingleton` trong DI để tái sử dụng kết nối HTTP/2.

### So sánh kích thước gói tin JSON và Protobuf (Bước 7)
Với cùng một bài nộp (`submissionId = 1001`, `assignmentId = 1`, `studentId = "SV001"`, câu trả lời 60 ký tự):

| Thành phần | REST / JSON | gRPC / Protobuf (+ 5 B khung gRPC) | Tỷ lệ |
|---|---:|---:|---:|
| Yêu cầu (`Request`) | 134 B | 79 B | 58% |
| Phản hồi (`Reply`) | 127 B | 84 B | 66% |
| **Tổng** | **261 B** | **163 B** | **62%** |

### Phá thử & khắc phục lỗi `answerText` bị `null` (Bước 8)
- **Tắt `Grading.GrpcService`**: gửi `POST /api/submissions` → API trả `HTTP 503` (`Dich vu cham bai khong phan hoi`).
- **Lỗi thật khi JSON thiếu trường `answerText`**: Protobuf C# không chấp nhận gán `null` cho trường kiểu `string`, dẫn đến `500 ArgumentNullException` nếu truyền trực tiếp `request.AnswerText`.
- **Cách khắc phục**: Trong `Submission.GrpcApi/Program.cs`, chuẩn hóa `request.StudentId ?? ""` và `request.AnswerText ?? ""` trước khi khởi tạo `GradeSubmissionRequest`, giúp API xử lý an toàn (trả điểm `3`) thay vì ném `500`.

### Hướng dẫn chạy
```powershell
# Cửa sổ 1 - Dịch vụ chấm bài gRPC (cổng 5101)
cd GrpcSubmissionSystem
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101

# Cửa sổ 2 - API biên REST -> gRPC (cổng 5000)
cd GrpcSubmissionSystem
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000

# Cửa sổ 3 - Gửi bài qua REST, xem lịch sử BT1 & chạy console đo kích thước
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
Invoke-RestMethod -Uri http://localhost:5000/api/submissions/history/SV001
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101
```

### Ảnh minh chứng EduSubmit gRPC
![Build GrpcSubmissionSystem và sinh mã grading.proto](images/03_edusubmit_build.png)

![Chạy 3 cửa sổ Grading.GrpcService, Submission.GrpcApi và REST/BT1](images/04_edusubmit_three_terminals.png)

![Đo kích thước JSON vs Protobuf và phá thử tắt Grading trả 503](images/05_edusubmit_size_and_503.png)
