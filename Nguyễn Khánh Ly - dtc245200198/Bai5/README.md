# Bài 5: Giao tiếp giữa các dịch vụ với gRPC

**Sinh viên:** Nguyễn Khánh Ly — `dtc245200198`  
**Môn học:** Phát triển ứng dụng phân tán

---

## Mục lục

1. [Giới thiệu bài thực hành](#1-giới-thiệu-bài-thực-hành)
2. [Công nghệ sử dụng](#2-công-nghệ-sử-dụng)
3. [Cấu trúc thư mục](#3-cấu-trúc-thư-mục)
4. [Hướng dẫn cài đặt và chạy](#4-hướng-dẫn-cài-đặt-và-chạy)
5. [Kết quả kiểm thử thực tế](#5-kết-quả-kiểm-thử-thực-tế)
6. [Giải thích thiết kế (5 câu hỏi)](#6-giải-thích-thiết-kế-5-câu-hỏi)
7. [Bảng số đo JSON / Protobuf](#7-bảng-số-đo-json--protobuf)
8. [Bảng phá thử](#8-bảng-phá-thử)
9. [BT1 – GetSubmissionHistory](#9-bt1--getsubmissionhistory)
10. [Hạn chế và hướng phát triển](#10-hạn-chế-và-hướng-phát-triển)
11. [Minh chứng](#11-minh-chứng)

---

## 1. Giới thiệu bài thực hành

- **Mục tiêu Bài 5:** Hiểu mô hình gọi thủ tục từ xa (RPC) và vai trò của stub hai đầu; nắm ba trụ cột của gRPC gồm HTTP/2, Protocol Buffers (`.proto`) và bốn kiểu gọi; phân biệt ranh giới API hướng máy khách (REST) với API nội bộ giữa các dịch vụ (gRPC); xử lý lỗi chuẩn qua `RpcException`/`StatusCode`, `Deadline` và `CancellationToken`.
- **Giới thiệu gRPC, HTTP/2 và Protobuf:**
  - **gRPC** là framework RPC mã nguồn mở chạy trên **HTTP/2**, cho phép một dịch vụ gọi hàm trên dịch vụ khác gần giống như gọi hàm cục bộ thông qua mã stub sinh tự động.
  - **HTTP/2** cho phép ghép nhiều luồng gọi song song (multiplexing) trên một kết nối TCP, nén header (HPACK) và truyền khung nhị phân.
  - **Protocol Buffers (Protobuf)** dùng tệp hợp đồng `.proto` làm giao diện chung, tuần tự hóa dữ liệu sang dạng nhị phân chỉ mang **số thứ tự trường** (field number) và giá trị, giúp kiểm tra kiểu ngay lúc biên dịch và giảm kích thước gói tin.
- **Phân biệt hai phần trong bài nộp:**
  - **Phần 2 – `CalcGrpc`:** Ví dụ độc lập để luyện tập kỹ thuật cơ bản của gRPC gồm 4 phép tính Unary (`Add`, `Subtract`, `Multiply`, `Divide`), xử lý mã lỗi, deadline, `CancellationToken` và server streaming (`MultiplicationTable`).
  - **Phần 3 – `GrpcSubmissionSystem` (EduSubmit):** Áp dụng kiến trúc lai thực tế: `Submission.GrpcApi` (cổng `5000`) mở REST/JSON cho bên ngoài và dùng gRPC/Protobuf gọi vào dịch vụ chấm nội bộ `Grading.GrpcService` (cổng `5101`), kèm ứng dụng console `Submission.GrpcClient` đo kích thước gói tin và kiểm thử BT1 `GetSubmissionHistory`.

---

## 2. Công nghệ sử dụng

- **.NET 10** (`net10.0`)
- **C#** (Minimal API & Console)
- **ASP.NET Core** (Kestrel cấu hình `Protocols: Http2` cho dịch vụ gRPC không TLS)
- **gRPC** (`Grpc.AspNetCore` `2.85.0`, `Grpc.Net.Client` `2.85.0`)
- **Protocol Buffers** (`Google.Protobuf` `3.36.2`)
- **Grpc.Tools** (`2.86.0` – biên dịch `.proto` sang mã C# khi build)
- **PowerShell** (gửi yêu cầu REST bằng `Invoke-RestMethod` và chạy kịch bản kiểm thử)

---

## 3. Cấu trúc thư mục

```text
Bai5/
├── README.md
├── requests.http
├── CalcGrpc/
│   ├── .gitignore
│   ├── CalcGrpc.slnx
│   └── src/
│       ├── CalcGrpcService/
│       │   ├── CalcGrpcService.csproj          (GrpcServices="Server")
│       │   ├── Program.cs                      (AddGrpc, MapGrpcService<CalculatorService>)
│       │   ├── appsettings.json                (Kestrel EndpointDefaults Protocols: Http2)
│       │   ├── Protos/calculator.proto         (service Calculator: 5 rpc, 4 message)
│       │   └── Services/CalculatorService.cs   (4 phep tinh + MultiplicationTable streaming)
│       └── CalcGrpcClient/
│           ├── CalcGrpcClient.csproj           (GrpcServices="Client" -> ../CalcGrpcService/Protos/calculator.proto)
│           └── Program.cs                      (4 phep tinh, loi, deadline, cancel, streaming)
└── GrpcSubmissionSystem/
    ├── .gitignore
    ├── GrpcSubmissionSystem.slnx
    ├── requests.http
    └── src/
        ├── Grading.GrpcService/
        │   ├── Grading.GrpcService.csproj      (GrpcServices="Server")
        │   ├── Program.cs                      (AddGrpc, Singleton GradeHistoryStore, MapGrpcService)
        │   ├── appsettings.json                (Kestrel EndpointDefaults Protocols: Http2)
        │   ├── Protos/grading.proto            (GradeSubmission + BT1 GetSubmissionHistory)
        │   └── Services/
        │       ├── GradeHistoryStore.cs        (Kho luu lich su thread-safe trong bo nho)
        │       └── GradingService.cs           (Cham diem theo do dai + tra lich su theo student_id)
        ├── Submission.GrpcApi/
        │   ├── Submission.GrpcApi.csproj       (GrpcServices="Client" -> ../Grading.GrpcService/Protos/grading.proto)
        │   ├── Program.cs                      (GET /, POST /api/submissions, DI GrpcChannel + Client, deadline 3s, 503)
        │   └── appsettings.json                (GradingUrl: http://localhost:5101)
        └── Submission.GrpcClient/
            ├── Submission.GrpcClient.csproj    (GrpcServices="Client" -> ../Grading.GrpcService/Protos/grading.proto)
            └── Program.cs                      (Goi gRPC truc tiep, do JSON vs Protobuf, kiem thu BT1)
```

---

## 4. Hướng dẫn cài đặt và chạy

### Điều kiện cần có

- Đã cài **.NET 10 SDK** (`dotnet --version`).
- Terminal PowerShell hoặc VS Code (nên cài extension **REST Client** nếu muốn chạy trực tiếp `requests.http`).

### Bước 1: Restore và Build hai solution

Từ thư mục `Bai5/`:

```powershell
# Phần 2: CalcGrpc
dotnet restore CalcGrpc/CalcGrpc.slnx
dotnet build CalcGrpc/CalcGrpc.slnx --no-restore

# Phần 3: GrpcSubmissionSystem
dotnet restore GrpcSubmissionSystem/GrpcSubmissionSystem.slnx
dotnet build GrpcSubmissionSystem/GrpcSubmissionSystem.slnx --no-restore
```

### Bước 2: Chạy Phần 2 – CalcGrpc (2 Terminal)

- **Terminal 1** (máy chủ ở cổng `5200`):

```powershell
cd CalcGrpc
dotnet run --project src/CalcGrpcService --urls http://localhost:5200
```

- **Terminal 2** (máy khách console):

```powershell
cd CalcGrpc
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

### Bước 3: Chạy Phần 3 – GrpcSubmissionSystem (3 Terminal)

- **Terminal 1** (dịch vụ chấm gRPC ở cổng `5101`):

```powershell
cd GrpcSubmissionSystem
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101
```

- **Terminal 2** (REST API ở cổng `5000`):

```powershell
cd GrpcSubmissionSystem
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000
```

- **Terminal 3** (gửi yêu cầu REST bằng PowerShell):

```powershell
Invoke-RestMethod -Method Post `
  -Uri http://localhost:5000/api/submissions `
  -ContentType "application/json" `
  -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong proto de tao client stub va server stub."}'
```

### Bước 4: Chạy Submission.GrpcClient (đo JSON/Protobuf và kiểm thử BT1)

Đảm bảo `Grading.GrpcService` đang chạy ở cổng `5101`, sau đó mở terminal khác:

```powershell
cd GrpcSubmissionSystem
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101
```

### Bước 5: Chạy `requests.http`

Mở tệp `requests.http` trong VS Code (cổng `5000`), chạy từng ca từ 1 đến 6 khi cả `Grading.GrpcService` và `Submission.GrpcApi` đang chạy. Riêng ca 7 (kiểm tra lỗi `503`), tắt `Grading.GrpcService` ở Terminal 1 trước rồi mới bấm `Send Request`.

---

## 5. Kết quả kiểm thử thực tế

### Build

- `CalcGrpc/CalcGrpc.slnx`: **Build succeeded, 0 Warning(s), 0 Error(s)**.
- `GrpcSubmissionSystem/GrpcSubmissionSystem.slnx`: **Build succeeded, 0 Warning(s), 0 Error(s)** cho cả 3 project.

### Kết quả chạy CalcGrpc (`http://localhost:5200`)

| Ca kiểm thử | Kết quả thực tế quan sát được |
| --- | --- |
| Bốn phép tính (`Add`, `Subtract`, `Multiply`, `Divide`) | `Add(10, 20) = 30`, `Subtract(10, 3) = 7`, `Multiply(7, 8) = 56`, `Divide(100, 4) = 25` |
| `Divide(10, 0)` | Bắt `RpcException`: `InvalidArgument - Khong the chia cho 0.` |
| `Add(1, 2)` với `deadline: DateTime.UtcNow.AddMilliseconds(-1)` | Bắt `RpcException`: `DeadlineExceeded` |
| `Add(3, 4)` với `CancellationTokenSource.Cancel()` | Bắt `RpcException`: `Cancelled - Call canceled by the client.` |
| Server streaming `MultiplicationTable(7, 200)` | Nhận đủ 10 dòng từ `7 x 1 = 7` đến `7 x 10 = 70`; server in `[Server] da gui dong 1..10` |
| Server streaming `MultiplicationTable(10, 200)` | Bắt `RpcException`: `InvalidArgument - So phai tu 1 den 9.` |
| Server streaming `MultiplicationTable(9, 200)` với `deadline = 700 ms` | Nhận 3 dòng (`9 x 1 = 9`, `9 x 2 = 18`, `9 x 3 = 27`), sau đó `DeadlineExceeded sau 3 dong`; server bắt `OperationCanceledException` và dừng an toàn |

### Kết quả chạy GrpcSubmissionSystem (`:5000` -> `:5101`)

| Ca kiểm thử | Kết quả thực tế quan sát được |
| --- | --- |
| `GET http://localhost:5000/` | `HTTP 200`: `{"service":"Submission.GrpcApi","status":"running","gradingUrl":"http://localhost:5101",...}` |
| `POST /api/submissions` (câu trả lời 60 ký tự) | `HTTP 200`: `submissionId = 1001`, `score = 8`, `grader = "Grading.GrpcService"`; Terminal 1 in `[Grading] cham bai 1001 cua SV001: 8 diem` |
| `POST /api/submissions` (câu trả lời ngắn `"ok"`) | `HTTP 200`: `submissionId = 1002`, `score = 3`, `feedback = "Bai nop can bo sung lap luan va vi du cu the hon."` |
| `POST /api/submissions` (câu trả lời >= 80 ký tự) | `HTTP 200`: `submissionId = 1003`, `score = 10`, `feedback = "Bai nop co cau tra loi ro rang, du thong tin chinh."` |
| Tắt `Grading.GrpcService` rồi gửi `POST /api/submissions` | `HTTP 503`: `title = "Dich vu cham bai khong phan hoi"`, `detail = "gRPC DeadlineExceeded: "` |
| `BT1 – GetSubmissionHistory` qua `Submission.GrpcClient` | `SV001` trả đúng 2 bản ghi (`1001`, `1002`); `SV002` chỉ chứa `1003` (không lẫn bài của `SV001`); `SV999` trả 0 bản ghi; `student_id = ""` trả `InvalidArgument - Thieu student_id.` |

---

## 6. Giải thích thiết kế (5 câu hỏi)

1. **Vì sao `Submission.GrpcApi` và `Grading.GrpcService` giao tiếp nội bộ bằng gRPC thay vì REST?**  
   Hai dịch vụ này nằm cùng phía sau ranh giới hệ thống và gọi nhau thường xuyên theo kiểu dịch vụ gọi dịch vụ. Dùng gRPC giúp có hợp đồng `.proto` chung kiểm tra kiểu ngay lúc biên dịch (tránh lệch tên trường như khi tự parse JSON), đóng gói nhị phân gọn hơn và tận dụng ghép luồng trên một kết nối HTTP/2 duy nhất (qua singleton `GrpcChannel`).

2. **Vì sao `.proto` được khai báo `Server` ở `Grading.GrpcService` và `Client` ở `Submission.GrpcApi` / `Submission.GrpcClient`?**  
   `Grading.GrpcService` là nơi cung cấp và thực thi nghiệp vụ chấm bài nên cần `GrpcServices="Server"` để `Grpc.Tools` sinh lớp trừu tượng `GradingService.GradingServiceBase` cho `GradingService` kế thừa và `override`. Ngược lại, `Submission.GrpcApi` và `Submission.GrpcClient` là bên gọi dịch vụ nên chỉ cần `GrpcServices="Client"` để sinh `GradingService.GradingServiceClient`, đồng thời trỏ chung vào tệp `../Grading.GrpcService/Protos/grading.proto` để bảo đảm chỉ có một nguồn hợp đồng duy nhất.

3. **Vì sao số thứ tự trường Protobuf quan trọng và không được tùy ý thay đổi?**  
   Khi truyền qua mạng, Protobuf không gửi tên trường mà chỉ gửi **số thứ tự trường** (ví dụ `1`, `2`, `3`, `4`) kèm kiểu dây và giá trị. Nếu một bên tự ý đổi số thứ tự (ví dụ đổi `a = 1; b = 2` thành `a = 2; b = 1`), chương trình vẫn biên dịch và chạy không báo lỗi nhưng dữ liệu giải mã ra bị tráo vị trí ngầm. Do đó, sau khi hợp đồng đã phát hành thì không đổi số thứ tự hay kiểu dữ liệu của trường cũ; khi cần mở rộng thì thêm trường mới với số thứ tự mới.

4. **So sánh kích thước JSON và Protobuf từ số liệu đo thật. Vì sao Protobuf nhỏ hơn nhưng gRPC không phải lúc nào cũng nhanh hơn?**  
   Với cùng một bản ghi nộp bài (`submissionId = 1001`, `assignmentId = 1`, `studentId = "SV001"`, `answerText` 60 ký tự), tổng kích thước nội dung yêu cầu + phản hồi đo thật là **261 byte** với JSON và **163 byte** với Protobuf (gồm 5 byte khung gRPC mỗi chiều, bằng khoảng **62,5%** so với JSON). Protobuf nhỏ hơn vì lược bỏ toàn bộ tên trường văn bản và dấu ngoặc JSON. Tuy nhiên, trên cùng một máy (`localhost`), khi gói tin nhỏ và gọi tuần tự từng lần, độ trễ mạng gần như bằng 0 nên chi phí xử lý HTTP/2 framing của gRPC có thể ngang hoặc nhỉnh hơn HTTP/1.1 REST; lợi thế tốc độ của gRPC chỉ thể hiện rõ qua mạng thật có độ trễ, khi gửi gói lớn, gọi đồng thời nhiều luồng (multiplexing) hoặc streaming.

5. **Vì sao REST được dùng ở biên ngoài còn gRPC dùng bên trong? Vì sao phải có deadline và trả 503 khi dịch vụ chấm không khả dụng?**  
   Trình duyệt web, ứng dụng di động và công cụ thử tay (PowerShell, REST Client) đều giao tiếp tự nhiên qua HTTP/1.1 + JSON; dịch vụ gRPC thuần HTTP/2 không phục vụ trực tiếp trình duyệt (trình duyệt gọi thẳng sẽ nhận lỗi `400`). Vì vậy `Submission.GrpcApi` đứng ở biên ngoài nhận REST/JSON, rồi dịch sang gRPC/Protobuf gọi `Grading.GrpcService` ở bên trong. Mọi lời gọi gRPC nội bộ phải đặt `deadline` (3 giây) để tránh API biên bị treo vô thời hạn khi dịch vụ chấm gặp sự cố, và bắt `RpcException` để trả `HTTP 503 Service Unavailable` rõ nghĩa cho máy khách thay vì làm sập API hoặc trả `500` chung chung.

---

## 7. Bảng số đo JSON / Protobuf

Số liệu đo thực tế từ lần chạy `Submission.GrpcClient` ngày 2026-12-09 với cùng một bài nộp (`submissionId = 1001`, `assignmentId = 1`, `studentId = "SV001"`, `answerText` 60 ký tự `"gRPC dung hop dong .proto de tao client stub va server stub."`):

| Nội dung đo | REST / JSON | gRPC / Protobuf (đã gồm 5 byte khung) | Nhận xét |
| --- | --- | --- | --- |
| Gói tin yêu cầu (`Request`) | 134 byte | 79 byte (74 B payload + 5 B khung) | Protobuf bằng 59,0% kích thước JSON vì không gửi tên trường |
| Gói tin phản hồi (`Response`) | 127 byte | 84 byte (79 B payload + 5 B khung) | Protobuf bằng 66,1% kích thước JSON |
| **Tổng cộng (Request + Response)** | **261 byte** | **163 byte** | **gRPC/Protobuf gọn hơn 98 byte (bằng 62,5% so với JSON)** |

Chuỗi Protobuf hex của yêu cầu đo được:  
`08E90710011A055356303031223C675250432064756E6720686F7020646F6E67202E70726F746F2064652074616F20636C69656E7420737475622076612073657276657220737475622E`

---

## 8. Bảng phá thử

| Thao tác | Dự đoán trước khi chạy | Kết quả thật | Giải thích |
| --- | --- | --- | --- |
| 1. Tắt `Grading.GrpcService` rồi gửi `POST /api/submissions` | API không kết nối được tới `:5101`, bắt `RpcException` và trả HTTP `503`. | **HTTP 503** (`title: "Dich vu cham bai khong phan hoi"`, `detail: "gRPC DeadlineExceeded: "`). | Kênh gRPC chờ kết nối/thử lại trên cổng đang đóng cho tới khi hết deadline 3 giây, ném `RpcException`, API chuyển sang HTTP `503` sạch sẽ. |
| 2. Đổi `GradingUrl` sang cổng `5999` rồi gửi `POST` | Sai địa chỉ nội bộ, kết nối thất bại, API trả HTTP `503`. | **HTTP 503** (`title: "Dich vu cham bai khong phan hoi"`, `detail: "gRPC DeadlineExceeded: "`). | Không có dịch vụ lắng nghe ở `:5999`; hết deadline 3 giây gRPC báo lỗi và API trả `503` đúng ranh giới lỗi. |
| 3. Gửi JSON thiếu trường `answerText` | API kiểm tra dữ liệu đầu vào và trả HTTP `400`, không văng `ArgumentNullException`. | **HTTP 400** (`detail: "answerText la truong bat buoc."`). | Endpoint kiểm tra `request.AnswerText is null` trước khi tạo `GradeSubmissionRequest`, chặn crash do Protobuf không nhận chuỗi `null`. |
| 4. Gửi JSON sai cú pháp (`{bad json`) | Bộ đọc JSON báo lỗi và API trả HTTP `400` không lộ stack trace. | **HTTP 400** (`title: "Du lieu JSON khong hop le"`, `detail: "Vui long kiem tra lai cu phap JSON."`). | Bắt `JsonException` khi `ReadFromJsonAsync` và trả `ProblemDetails` 400 an toàn. |
| 5. Gửi `GET /api/submissions` | Endpoint chỉ đăng ký `POST` nên trả HTTP `405 Method Not Allowed`. | **HTTP 405** (Method Not Allowed). | Minimal API từ chối phương thức HTTP không khớp với `MapPost`. |
| 6. Mở `http://localhost:5101/` bằng HTTP/1.1 | Kestrel ở `:5101` chỉ bật HTTP/2 nên từ chối kết nối HTTP/1.1 bằng mã `400`. | **HTTP 400**: `An HTTP/1.x request was sent to an HTTP/2 only endpoint.` | Dịch vụ gRPC nội bộ không phục vụ trình duyệt hay HTTP/1.1 thông thường. |
| 7. Bỏ cấu hình HTTP/2 trên `Grading.GrpcService` (`Protocols = Http1`) rồi gửi `POST` qua API | Client gRPC ép dùng HTTP/2 trên kết nối không TLS nên bị Kestrel từ chối với lỗi giao thức `HTTP_1_1_REQUIRED`. | **HTTP 503** (`gRPC Internal: ... HTTP/2 error code 'HTTP_1_1_REQUIRED' (0xd)`). | Chạy `http://` không TLS bắt buộc khai báo `"Protocols": "Http2"` cho Kestrel; thiếu cấu hình này sẽ lỗi giao thức (đã khôi phục lại `"Http2"` sau khi thử). |

---

## 9. BT1 – GetSubmissionHistory

- **Mục tiêu:** Cho phép tra cứu toàn bộ lịch sử các bài đã được `Grading.GrpcService` chấm của một sinh viên theo `student_id`.
- **Hợp đồng RPC** (trong `src/Grading.GrpcService/Protos/grading.proto`, package `edusubmit.grading`, service `GradingService`):
  - Tuyến gRPC: `/edusubmit.grading.GradingService/GetSubmissionHistory`
  - RPC: `rpc GetSubmissionHistory (HistoryRequest) returns (HistoryReply);`
  - `HistoryRequest { string student_id = 1; }`
  - `HistoryReply { string student_id = 1; repeated GradeRecord records = 2; }`
  - `GradeRecord { int32 submission_id = 1; int32 assignment_id = 2; string student_id = 3; int32 score = 4; string feedback = 5; string graded_at = 6; }`
- **Cách hoạt động:** `GradeHistoryStore` được đăng ký `Singleton` trong DI của `Grading.GrpcService`, sử dụng `lock` để bảo đảm an toàn đa luồng và cấp `submission_id` duy nhất không trùng lặp. Mỗi lần `GradeSubmission` chạy xong sẽ ghi một `GradeRecord` vào kho. Khi `GetSubmissionHistory` được gọi, dịch vụ kiểm tra `student_id` rỗng (ném `InvalidArgument`) rồi lọc các bản ghi khớp `student_id`.
- **Kết quả kiểm thử:** Chạy `Submission.GrpcClient` chấm 2 bài cho `SV001` (`1001`, `1002`) và 1 bài cho `SV002` (`1003`). Gọi `GetSubmissionHistory("SV001")` trả đúng 2 bản ghi của `SV001`; gọi `GetSubmissionHistory("SV002")` chỉ trả 1 bản ghi của `SV002`; gọi với `SV999` trả 0 bản ghi; gọi với `""` nhận `StatusCode.InvalidArgument`.
- **Vì sao phải lọc theo `student_id`:** Đảm bảo tính riêng tư và đúng nghiệp vụ: mỗi sinh viên chỉ xem được kết quả bài nộp của chính mình, không bị lộ hoặc lẫn bản ghi chấm điểm của sinh viên khác.

---

## 10. Hạn chế và hướng phát triển

- **Lưu trữ trong bộ nhớ:** `GradeHistoryStore` hiện dùng `List<GradeRecord>` trong RAM nên dữ liệu lịch sử bị mất khi khởi động lại `Grading.GrpcService`. Hướng phát triển là lưu xuống cơ sở dữ liệu (SQLite/PostgreSQL/SQL Server).
- **Chấm điểm giả lập:** Hiện mới tính điểm theo độ dài chuỗi `AnswerText` sau `Trim()`. Có thể mở rộng chấm theo từ khóa, test case hoặc tích hợp dịch vụ chấm tự động thực tế.
- **Chưa có TLS và xác thực:** Các kết nối nội bộ đang chạy qua `http://` không TLS và chưa kiểm tra JWT/API key ở biên ngoài hay mTLS giữa các dịch vụ nội bộ.
- **Chưa làm BT2/BT3/BT4 mở rộng:** Bài nộp tập trung hoàn thiện đầy đủ Phần 2 (`CalcGrpc`), Phần 3 (`EduSubmit`) và **BT1** bắt buộc; chưa bổ sung server streaming `WatchSubmissions` (BT2) hay `notification.proto` (BT4).

---

## 11. Minh chứng

1. **Build thành công cả hai solution (`CalcGrpc` và `GrpcSubmissionSystem`):**

![Build thanh cong CalcGrpc va GrpcSubmissionSystem](images/1-build.png)

2. **Phần 2 – `CalcGrpc` chạy thành công (4 phép tính, mã lỗi, deadline, `CancellationToken`):**

![CalcGrpc chay thanh cong](images/2-calcgrpc.png)

3. **Phần 2 – `CalcGrpc` Server Streaming (bảng cửu chương 7 đủ 10 dòng và deadline 700 ms):**

![CalcGrpc server streaming](images/3-calcgrpc-streaming.png)

4. **Phần 3 – Ba Terminal của EduSubmit (`Grading.GrpcService`, `Submission.GrpcApi`, PowerShell `POST /api/submissions` trả kết quả và log `[Grading]`):**

![Ba Terminal EduSubmit va POST tra ket qua](images/4-edusubmit-3-terminal.png)

5. **Phần 3 – Đo JSON/Protobuf và kiểm thử BT1 `GetSubmissionHistory` bằng `Submission.GrpcClient`:**

![Submission.GrpcClient do kich thuoc va lich su BT1](images/5-client-bt1.png)

6. **Phá thử tắt dịch vụ chấm `Grading.GrpcService` trả HTTP `503`:**

![Pha thu tat dich vu cham tra HTTP 503](images/6-pha-thu-503.png)
