# BÀI 5: GIAO TIẾP GIỮA CÁC DỊCH VỤ VỚI gRPC

- **Học phần:** Phát triển ứng dụng phân tán
- **Sinh viên thực hiện:** Vương Quốc Khoa
- **Mã sinh viên:** `dtc245200131`
- **Lớp:** `CNTTK23E`
- **Công nghệ:** C# / .NET 10, ASP.NET Core Minimal API, `Grpc.AspNetCore`, `Google.Protobuf`, `Grpc.Net.Client`, `Grpc.Tools`, HTTP/2

---

## 1. Cấu trúc thư mục Bài 5

```text
Vương Quốc Khoa - dtc245200131/Bai5/
├─ README.md                                        # Tài liệu tổng quan & hướng dẫn review Bài 5
├─ CalcGrpc/                                        # PHẦN 2: Ví dụ gRPC cơ bản (cổng 5200)
│  ├─ CalcGrpc.slnx
│  ├─ README.md                                     # Báo cáo kết quả chạy & bảng phá thử CalcGrpc
│  └─ src/
│     ├─ CalcGrpcService/                           # Máy chủ gRPC (HTTP/2 · cổng 5200)
│     │  ├─ Protos/calculator.proto                 # Hợp đồng duy nhất (Unary + Server Streaming)
│     │  ├─ Services/CalculatorService.cs           # Add, Subtract, Multiply, Divide, MultiplicationTable, Sqrt, Countdown
│     │  ├─ appsettings.json                        # Kestrel EndpointDefaults.Protocols = Http2
│     │  └─ Program.cs
│     └─ CalcGrpcClient/                            # Máy khách Console kiểm thử Unary, Lỗi, Deadline, Cancel, Streaming
│        └─ Program.cs
└─ GrpcSubmissionSystem/                            # PHẦN 3: EduSubmit gRPC (cổng 5000 & 5101)
   ├─ GrpcSubmissionSystem.slnx
   ├─ requests.http                                 # 10 ca kiểm thử REST API biên (cổng 5000)
   ├─ README.md                                     # 5 câu hỏi thiết kế, giải thích kỹ thuật, số đo JSON/Protobuf, bảng phá thử
   └─ src/
      ├─ Grading.GrpcService/                       # Dịch vụ chấm bài nội bộ (gRPC HTTP/2 · cổng 5101)
      │  ├─ Protos/grading.proto                    # GradeSubmission + BT1 GetSubmissionHistory + BT2 WatchSubmissions
      │  ├─ Protos/notification.proto               # BT4: Thiết kế hợp đồng thông báo có enum NotificationKind
      │  ├─ Services/GradingStore.cs                # Lưu lịch sử in-memory + Channel pub/sub
      │  ├─ Services/GradingService.cs              # Hiện thực GradingServiceBase
      │  └─ Program.cs
      ├─ Submission.GrpcApi/                        # API biên hướng máy khách (REST/JSON · cổng 5000 -> gọi gRPC :5101)
      │  ├─ appsettings.json                        # "GradingUrl": "http://localhost:5101"
      │  └─ Program.cs                              # DI GrpcChannel/Client, POST /api/submissions, GET history, POST /api/grading (BT3)
      └─ Submission.GrpcClient/                     # Máy khách Console gọi gRPC trực tiếp + đo JSON/Protobuf + BT1/BT2/BT3
         └─ Program.cs
```

---

## 2. Hướng dẫn biên dịch và chạy nhanh

### A. Chạy Phần 2 — `CalcGrpc` (2 cửa sổ terminal)
```powershell
# Cửa sổ 1: Biên dịch & chạy máy chủ gRPC (cổng 5200)
cd CalcGrpc
dotnet build CalcGrpc.slnx
dotnet run --project src/CalcGrpcService --urls http://localhost:5200

# Cửa sổ 2: Chạy máy khách Console
cd CalcGrpc
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

### B. Chạy Phần 3 — `GrpcSubmissionSystem` (3 cửa sổ terminal)
```powershell
# Cửa sổ 1: Biên dịch & chạy dịch vụ chấm gRPC nội bộ (cổng 5101)
cd GrpcSubmissionSystem
dotnet build GrpcSubmissionSystem.slnx
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101

# Cửa sổ 2: Chạy REST API biên (cổng 5000)
cd GrpcSubmissionSystem
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000

# Cửa sổ 3: Gửi bài qua REST hoặc chạy máy khách gRPC trực tiếp (đo byte + BT1 + BT2 + BT3)
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'

cd GrpcSubmissionSystem
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101 http://localhost:5000
```

---

## 3. Tóm tắt kết quả kiểm thử & Đối chiếu tiêu chí chấm điểm

| Tiêu chí | Nội dung đã hoàn thiện | Chi tiết |
|---|---|---|
| **1. Chạy được** | Build `0 Warning(s), 0 Error(s)` cho cả 2 solution; `CalcGrpc` chạy đủ 4 phép + `Sqrt` + `MultiplicationTable` + `Countdown`; `POST :5000/api/submissions` gọi gRPC `:5101` trả điểm & `grader = "Grading.GrpcService"`; có **BT1 `GetSubmissionHistory`** (đúng tên RPC & số thứ tự trường `1..6`), **BT2 `WatchSubmissions`**, **BT3** và **BT4 `notification.proto`**. | [CalcGrpc/README.md](./CalcGrpc/README.md)<br>[GrpcSubmissionSystem/README.md](./GrpcSubmissionSystem/README.md) |
| **2. `requests.http`** | **10 ca REST ở cổng 5000**: `GET /`, nộp bài đúng (8đ), câu trả lời ngắn (3đ), câu trả lời dài (10đ), thiếu `answerText` (đã sửa lỗi 500 → trả `400`), JSON hỏng (`400`), sai `Content-Type` (`415`), `GET /api/submissions` (`405`), xem lịch sử BT1, và hướng dẫn ca tắt dịch vụ chấm (`503`). | [GrpcSubmissionSystem/requests.http](./GrpcSubmissionSystem/requests.http) |
| **3. Giải thích** | Trả lời đầy đủ 5 câu hỏi thiết kế gRPC; vì sao dùng `GrpcServices="Server"` / `"Client"` trên cùng 1 tệp `.proto`; phân biệt API biên ngoài (REST/JSON) và API nội bộ (gRPC/Protobuf); bảng số đo JSON vs Protobuf (1 yêu cầu: `134 B` vs `79 B` = `59.0%`; BT3 100 lượt trên socket: `56 200 B` vs `44 058 B` = `78.4%`) và giải thích nguyên nhân. | [GrpcSubmissionSystem/README.md](./GrpcSubmissionSystem/README.md) |
| **4. Phá thử** | Bảng 4 cột (`Thao tác | Dự đoán | Kết quả thật | Giải thích`): **7 dòng** cho `CalcGrpc` và **8 dòng** cho `GrpcSubmissionSystem` (đổi số thứ tự trường, tắt dịch vụ chấm → `503`, thiếu `Http2`, gọi HTTP/1.1 vào cổng gRPC → `400`, thiếu `answerText`...). | [CalcGrpc/README.md](./CalcGrpc/README.md#4-bảng-phá-thử-calcgrpc-dự-đoán-trước--chạy-thật--giải-thích)<br>[GrpcSubmissionSystem/README.md](./GrpcSubmissionSystem/README.md#5-bảng-phá-thử-edusubmit-grpc-dự-đoán-trước--chạy-thật--giải-thích) |
| **5. Git & Cấu trúc** | 8 commit theo bước rõ ràng (`Bai5 - B1` → `Bai5 - E4`), không chứa `bin/`, `obj/`. | Lịch sử commit trên nhánh `main` |
