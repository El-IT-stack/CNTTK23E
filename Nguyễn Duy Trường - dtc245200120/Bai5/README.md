# Bài 5 – gRPC và Protocol Buffers

**Môn học:** Phát triển ứng dụng phân tán  
**Sinh viên:** Nguyễn Duy Trường  
**Mã sinh viên:** DTC245200120  
**Lớp:** CNTT K23E

## 1. Mục tiêu bài thực hành

- Hiểu cách xây dựng hợp đồng gRPC bằng tệp `.proto` và sinh mã C# bằng `Grpc.Tools`.
- Xây dựng dịch vụ tính toán CalcGrpc với lời gọi unary và server streaming.
- Sử dụng `RpcException`, `StatusCode`, deadline và cancellation token để xử lý lỗi.
- Áp dụng gRPC vào giao tiếp nội bộ giữa API nộp bài và dịch vụ chấm bài EduSubmit.
- So sánh kích thước JSON với Protobuf, kiểm thử lỗi và thực hiện BT1 – GetSubmissionHistory.

## 2. Cấu trúc thư mục

```text
Bai5/
├── CalcGrpc/
│   ├── CalcGrpc.slnx
│   └── src/
│       ├── CalcGrpcService/
│       └── CalcGrpcClient/
├── GrpcSubmissionSystem/
│   ├── GrpcSubmissionSystem.slnx
│   └── src/
│       ├── Grading.GrpcService/
│       ├── Submission.GrpcApi/
│       └── Submission.GrpcClient/
├── anh/
├── requests.http
└── README.md
```

Môi trường thực hành: .NET 10, C#, ASP.NET Core, Visual Studio Code, PowerShell, REST Client và Git.

## 3. Phần thực hành CalcGrpc

### B1. Tạo solution và project

Tạo hai project `CalcGrpcService` (máy chủ) và `CalcGrpcClient` (máy khách console). Máy chủ sử dụng `Grpc.AspNetCore`; máy khách sử dụng `Google.Protobuf`, `Grpc.Net.Client` và `Grpc.Tools`.

![B1 - Tao solution](anh/bai1-b1.png)

### B2. Xây dựng hợp đồng calculator.proto

Khai báo dịch vụ `Calculator` thuộc package `calc`. Bốn phép tính `Add`, `Subtract`, `Multiply`, `Divide` sử dụng unary; `MultiplicationTable` sử dụng server streaming. `CalcRequest` có hai trường `a` và `b`, còn `CalcReply` chứa `result`.

![B2 - Hop dong calculator.proto](anh/Bai1-b2.png)

### B3. Sinh mã C# từ Protobuf

Khai báo `GrpcServices="Server"` trong project máy chủ để sinh lớp cơ sở `CalculatorBase`; khai báo `GrpcServices="Client"` trong máy khách để sinh `CalculatorClient`. Hai phía dùng chung một tệp `calculator.proto`, tránh sai lệch hợp đồng.

![B3 - Sinh ma tu proto](anh/bai1-b3.png)

### B4. Hiện thực CalculatorService

Lớp `CalculatorService` kế thừa lớp cơ sở được sinh từ hợp đồng. Các thủ tục thực hiện phép cộng, trừ, nhân, chia. Nếu mẫu số bằng 0, dịch vụ ném `RpcException` với `StatusCode.InvalidArgument`.

![B4 - CalculatorService](anh/Bai1-b4.png)

### B5. Cấu hình máy chủ gRPC

Đăng ký dịch vụ bằng `AddGrpc()` và `MapGrpcService<CalculatorService>()`. Cấu hình Kestrel sử dụng HTTP/2 để phục vụ gRPC qua `http://localhost:5200` trong môi trường thực hành không TLS.

![B5 - Cau hinh may chu](anh/bai1-b5.png)

### B6. Gọi các thủ tục unary

Máy khách tạo `GrpcChannel`, khởi tạo `CalculatorClient` và gọi các phương thức bất đồng bộ. Stub giúp đóng gói và giải mã dữ liệu, không phải tự tạo JSON hay URL cho mỗi thủ tục.

![B6 - Goi unary](anh/bai1-b6.png)

### B7. Xử lý lỗi, deadline và hủy yêu cầu

| Ca kiểm thử | Kết quả mong đợi |
|---|---|
| Chia cho 0 | `InvalidArgument` |
| Deadline đã hết hạn | `DeadlineExceeded` |
| Cancellation token đã bị hủy | `Cancelled` |

Deadline giới hạn thời gian chờ; cancellation token cho phép bên gọi chủ động dừng yêu cầu. Máy chủ có thể sử dụng `context.CancellationToken` để dừng xử lý khi cần.

![B7 - Xu ly loi va deadline](anh/bai1-b7.png)

### B8. Server streaming

`MultiplicationTable` nhận một yêu cầu và gửi lần lượt 10 dòng bảng cửu chương. Máy khách dùng `await foreach` để đọc `ResponseStream`. Khác với unary chỉ trả một phản hồi, server streaming cho phép nhận từng phần kết quả trong khi máy chủ vẫn xử lý.

![B8 - Server streaming](anh/bai1-b8.png)

### Cách chạy CalcGrpc

Mở hai terminal tại thư mục `Bai5/CalcGrpc`.

Terminal 1:

```powershell
dotnet build
dotnet run --project src/CalcGrpcService --urls http://localhost:5200
```

Terminal 2:

```powershell
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

Các kết quả cần đối chiếu với ảnh minh chứng: cộng, trừ, nhân, chia; lỗi chia cho 0; deadline; hủy lời gọi; bảng cửu chương gồm 10 dòng và trường hợp luồng bị cắt bởi deadline.

**Luyện tập A – Sqrt:** Theo slide 45, đây là yêu cầu bắt buộc. Cần xác nhận hợp đồng `Sqrt(SqrtRequest) returns (CalcReply)` và kết quả `Sqrt(16) = 4`, `Sqrt(-4)` trả `InvalidArgument` trước khi nộp. Chưa có ảnh xác nhận riêng cho mục này.

## 4. Phần thực hành EduSubmit gRPC

### Kiến trúc hệ thống

```mermaid
flowchart LR
    A[May khach / REST Client] -->|REST JSON :5000| B[Submission.GrpcApi]
    B -->|gRPC Protobuf :5101| C[Grading.GrpcService]
    D[Submission.GrpcClient] -->|gRPC truc tiep :5101| C
```

API nộp bài là cửa vào của hệ thống. API tiếp nhận JSON từ máy khách, chuyển thành thông điệp Protobuf, gọi dịch vụ chấm bài qua gRPC rồi trả kết quả JSON. Console client có thể gọi trực tiếp dịch vụ chấm bài để kiểm thử.

### E1. Tạo solution và ba project

- `Grading.GrpcService`: dịch vụ chấm bài, cổng 5101.
- `Submission.GrpcApi`: REST API nhận bài nộp, cổng 5000.
- `Submission.GrpcClient`: máy khách console dùng để gọi gRPC trực tiếp.

![E1 - Tao solution EduSubmit](anh/bai2-b1.png)

### E2. Tạo hợp đồng grading.proto

Khai báo dịch vụ `GradingService`, package `edusubmit.grading`, phương thức unary `GradeSubmission` và các message yêu cầu, phản hồi. Server và hai client tham chiếu chung hợp đồng `.proto`.

![E2 - grading.proto](anh/bai2-b2.png)

### E3. Xây dựng dịch vụ chấm bài

Dịch vụ nhận nội dung câu trả lời, loại bỏ khoảng trắng ở hai đầu bằng `Trim()` và chấm điểm giả lập theo số ký tự:

| Độ dài | Điểm |
|---|---:|
| Từ 80 ký tự | 10 |
| 40–79 ký tự | 8 |
| 12–39 ký tự | 6 |
| Dưới 12 ký tự | 3 |

Phản hồi chứa mã bài nộp, điểm, nhận xét và tên dịch vụ chấm `Grading.GrpcService`. Đây là quy tắc mô phỏng, không phải phương pháp đánh giá chất lượng bài làm thực tế.

![E3 - GradingService](anh/bai2-b3.png)

### E4. Đăng ký gRPC Client vào DI

`Submission.GrpcApi` đọc `GradingUrl` từ `appsettings.json`, tạo `GrpcChannel` tới `http://localhost:5101`, đăng ký channel và `GradingServiceClient` bằng `AddSingleton()`. Endpoint `GET /` dùng để kiểm tra API đang hoạt động.

![E4 - Cau hinh DI](anh/bai2-b4.png)

### E5. Tạo POST /api/submissions

API nhận bài nộp JSON, tạo `GradeSubmissionRequest`, gọi `GradeSubmissionAsync()` với deadline 3 giây và trả JSON. Khi gặp `RpcException`, API trả HTTP 503 thay vì để ngoại lệ gRPC trở thành lỗi 500 không rõ nguyên nhân.

![E5 - POST submissions](anh/bai2-b5.png)

### E6. Kiểm thử bằng ba terminal

Chạy dịch vụ chấm tại cổng 5101, API tại cổng 5000 và gửi bài nộp bằng PowerShell. Đối chiếu điểm trả về, trường `grader` và log `[Grading]` ở dịch vụ chấm bài để kiểm tra lời gọi nội bộ.

![E6 - Kiem thu REST goi gRPC](anh/bai2-b6.png)

### E7. Gọi gRPC trực tiếp

Console client gọi `GradeSubmissionAsync()` mà không đi qua REST API. Kích thước JSON được tính bằng `Encoding.UTF8.GetByteCount()` sau khi serialize. Kích thước gRPC được tính bằng `CalculateSize() + 5`, gồm dữ liệu Protobuf và 5 byte khung thông điệp.

![E7 - So sanh JSON va Protobuf](anh/bai2-b7.png)

### E8. Phá thử và thực hiện BT1

Kiểm tra tình huống dịch vụ chấm không khả dụng, dữ liệu JSON không hợp lệ và truy cập trực tiếp cổng HTTP/2 bằng trình duyệt. Sửa lỗi thiếu `answerText` để API trả HTTP 400. Bổ sung `GetSubmissionHistory` và lưu lại mỗi kết quả chấm bài.

Chi tiết kiểm thử và minh chứng trình bày tại mục 7 và 8.

## 5. Trả lời năm câu hỏi thiết kế gRPC

### 5.1. Ranh giới giao tiếp nằm ở đâu?

Máy khách bên ngoài giao tiếp với `Submission.GrpcApi` bằng REST/JSON. API sử dụng gRPC để gọi `Grading.GrpcService` ở bên trong. Cần nhận điểm trước khi phản hồi cho sinh viên nên dùng mô hình yêu cầu–phản hồi, thay vì gửi thông báo rồi trả về ngay. Trong C#, lời gọi mạng vẫn sử dụng `await` bất đồng bộ.

### 5.2. Chọn thủ tục và kiểu gọi nào?

`GradeSubmission` sử dụng unary vì một bài nộp cần một kết quả chấm. `GetSubmissionHistory` cũng là unary: một mã sinh viên trả về một phản hồi chứa danh sách các bài đã chấm (`repeated`). Nếu mở rộng chức năng theo dõi bài mới `WatchSubmissions` (BT2), server streaming phù hợp vì máy chủ có thể gửi nhiều kết quả theo thời gian. BT2 là phương án mở rộng, không phải chức năng đã hiện thực trong BT1.

### 5.3. Thông điệp trao đổi gồm những trường nào?

| GradeSubmissionRequest | Kiểu | Số trường |
|---|---|---:|
| submission_id | int32 | 1 |
| assignment_id | int32 | 2 |
| student_id | string | 3 |
| answer_text | string | 4 |

| GradeSubmissionReply | Kiểu | Số trường |
|---|---|---:|
| submission_id | int32 | 1 |
| score | int32 | 2 |
| feedback | string | 3 |
| grader | string | 4 |

Protobuf nhận diện trường theo số thứ tự, vì vậy không được tự ý đổi số của trường đang sử dụng. Tệp `.proto` là hợp đồng chung giữa các dịch vụ.

### 5.4. Xử lý lỗi và giới hạn thời gian như thế nào?

API đặt deadline 3 giây khi gọi dịch vụ chấm. Nếu dịch vụ bị tắt hoặc không phản hồi đúng hạn, API bắt `RpcException` và trả HTTP 503. Với yêu cầu thiếu `answerText`, API kiểm tra trước khi tạo thông điệp Protobuf và trả HTTP 400. Việc xử lý lỗi giúp máy khách phân biệt dữ liệu sai với dịch vụ nội bộ không khả dụng.

### 5.5. Kết nối và sinh mã Server/Client như thế nào?

`GrpcChannel` kết nối tới địa chỉ cấu hình `GradingUrl`. `Grpc.Tools` sinh mã từ `grading.proto` khi build. `GrpcServices="Server"` sinh lớp cơ sở để hiện thực nghiệp vụ; `GrpcServices="Client"` sinh stub để gọi thủ tục từ API hoặc console. Chỉ duy trì một bản hợp đồng trong project `Grading.GrpcService` để các phía sử dụng thống nhất.

## 6. So sánh JSON và Protobuf

Bảng dưới đây là số liệu đối chiếu theo slide 58 và dữ liệu mẫu E7. Các giá trị khớp với kích thước tính theo đoạn code mẫu; cần đối chiếu lại với ảnh E7 khi nộp.

| Nội dung | JSON (byte) | Protobuf + khung gRPC (byte) | Tỷ lệ giảm |
|---|---:|---:|---:|
| Yêu cầu | 134 | 79 | 41,04% |
| Phản hồi | 127 | 84 | 33,86% |
| Tổng | 261 | 163 | 37,55% |

Tỷ lệ giảm tổng kích thước: `(261 - 163) / 261 × 100% = 37,55%`.

Protobuf có kích thước nhỏ hơn vì biểu diễn nhị phân và mã hóa trường bằng số thứ tự, không lặp lại tên trường như JSON. Tuy nhiên, đây chỉ là số byte nội dung JSON so với Protobuf cộng 5 byte khung thông điệp gRPC, chưa tính toàn bộ HTTP header, HTTP/2 frame hay dữ liệu trên socket.

Không thể kết luận gRPC luôn nhanh hơn REST chỉ từ bảng kích thước. Thời gian thực tế còn phụ thuộc vào mạng, cách tái sử dụng kết nối, tải hệ thống và kích thước thông điệp. Chưa thực hiện phép đo 100 lần của BT3 trong phạm vi minh chứng này.

## 7. Bảng phá thử hệ thống

Bảng phân biệt kết quả đã quan sát và kết quả còn cần đối chiếu. Các ca chưa xác nhận không được ghi là đã chạy thành công.

| Thao tác | Dự đoán | Kết quả thật / trạng thái | Giải thích |
|---|---|---|---|
| Gửi JSON thiếu `answerText` trước khi sửa | HTTP 500 | HTTP 500, `ArgumentNullException` | Chuỗi Protobuf không nhận null |
| Gửi JSON thiếu `answerText` sau khi sửa | HTTP 400 | HTTP 400 Bad Request | API kiểm tra trường bị thiếu trước khi gọi gRPC |
| Mở `http://localhost:5101` bằng trình duyệt | HTTP/1.x không được hỗ trợ | Hiển thị `An HTTP/1.x request was sent to an HTTP/2 only endpoint.` | Máy chủ gRPC được cấu hình chỉ nhận HTTP/2 |
| Tra cứu lịch sử với mã sinh viên chỉ có khoảng trắng | `InvalidArgument` | `InvalidArgument - Thieu student_id.` | Dịch vụ kiểm tra dữ liệu đầu vào |
| Tắt dịch vụ chấm rồi gửi bài hợp lệ | HTTP 503, `Unavailable` | Cần đối chiếu ảnh `bai2-b8-503.png` và ảnh REST Client sau khi tắt dịch vụ | API không kết nối được dịch vụ nội bộ |
| Gửi JSON sai cú pháp | HTTP 400 | Cần xác nhận lại phản hồi | JSON không hợp lệ nên không thể đọc yêu cầu |

### 7.1. Lỗi khi tắt dịch vụ chấm

![Kiem thu tat dich vu cham](anh/bai2-b8-503.png)

### 7.2. Lỗi thiếu answerText trước khi sửa

![Loi 500 khi thieu answerText](anh/bai2-b8-thieu-answer.png)

### 7.3. Sửa lỗi thiếu answerText

Thay `AnswerText` thành kiểu `string?` ở record nhận JSON và kiểm tra `request.AnswerText is null`. Nếu thiếu nội dung, API trả `Results.BadRequest()` trước khi tạo thông điệp gRPC.

![Sau khi sua - HTTP 400](anh/bai2-b8-fix400.png)

### 7.4. Kiểm tra HTTP/2

![HTTP2 only endpoint](anh/bai2-b8-http2.png)

## 8. BT1 – GetSubmissionHistory (bắt buộc)

### 8.1. Hợp đồng và cách hiện thực

Bổ sung vào `grading.proto`:

```protobuf
rpc GetSubmissionHistory (HistoryRequest) returns (HistoryReply);
```

`HistoryRequest` chứa `student_id = 1`. `HistoryReply` chứa `student_id = 1` và `repeated GradeRecord records = 2`.

| GradeRecord | Kiểu | Số trường |
|---|---|---:|
| submission_id | int32 | 1 |
| assignment_id | int32 | 2 |
| student_id | string | 3 |
| score | int32 | 4 |
| feedback | string | 5 |
| graded_at | string | 6 |

Dịch vụ dùng `ConcurrentQueue<GradeRecord>` để lưu kết quả chấm bài trong bộ nhớ. Khi truy vấn, dịch vụ lọc bản ghi theo `StudentId`. API dùng `Interlocked.Increment()` để cấp mã bài nộp tăng dần. Thời gian chấm được lưu dưới dạng chuỗi ISO 8601. Dữ liệu hiện chỉ tồn tại trong RAM và mất khi khởi động lại dịch vụ.

### 8.2. Kết quả kiểm thử thực tế

| Mã bài nộp | Sinh viên | Điểm |
|---:|---|---:|
| 1001 | SV001 | 8 |
| 1002 | SV002 | 3 |
| 1003 | SV001 | 10 |

- Tra cứu SV001: nhận đúng hai bài 1001 và 1003, lần lượt 8 và 10 điểm.
- Tra cứu SV002: nhận đúng một bài 1002, 3 điểm.
- Tra cứu mã sinh viên chỉ có khoảng trắng: nhận `InvalidArgument - Thieu student_id.`

![BT1 - Ket qua tra cuu lich su](anh/bai2-b8-history.png)

## 9. Kiểm thử REST bằng requests.http

File [requests.http](requests.http) chứa sáu yêu cầu REST tại cổng 5000.

| STT | Ca kiểm thử | Kết quả mong đợi |
|---:|---|---|
| 1 | GET / | 200 OK |
| 2 | POST bài nộp hợp lệ | 200 OK, score = 8 |
| 3 | POST câu trả lời ngắn `ok` | 200 OK, score = 3 |
| 4 | POST thiếu answerText | 400 Bad Request |
| 5 | POST JSON sai cú pháp | 400 Bad Request |
| 6 | POST khi tắt Grading.GrpcService | 503 Service Unavailable |

Chạy các ca 1–5 khi cả hai dịch vụ hoạt động. Với ca 6, dừng dịch vụ chấm cổng 5101 nhưng giữ API cổng 5000 đang chạy.

![File requests.http](anh/bai2-requests.png)

![Phan hoi bai nop hop le](anh/bai2-requests-200.png)

![Phan hoi HTTP 400](anh/bai2-requests-400.png)

<!-- Ảnh REST Client 503 cần được chụp lại sau khi tắt dịch vụ chấm; chỉ bỏ dấu comment khi ảnh thật sự hiển thị HTTP 503.
![Phan hoi HTTP 503](anh/bai2-requests-503.png)
-->

## 10. Hướng dẫn chạy EduSubmit

Mở ba terminal tại `Bai5/GrpcSubmissionSystem`.

**Terminal 1 – dịch vụ chấm bài:**

```powershell
dotnet build
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101
```

**Terminal 2 – REST API:**

```powershell
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000
```

**Terminal 3 – gửi bài nộp:**

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
```

**Gọi gRPC trực tiếp và đo kích thước:**

```powershell
dotnet run --project src/Submission.GrpcClient
```

**Tra cứu lịch sử:**

```powershell
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101 history SV001
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101 history SV002
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101 history " "
```

Cần gửi bài nộp trước khi tra cứu lịch sử. Nếu chạy lại bài đo E7, hệ thống cũng ghi một bản ghi chấm bài; số lượng lịch sử vì vậy có thể thay đổi.

## 11. Kết luận

Qua bài thực hành, em hiểu được quy trình xây dựng dịch vụ gRPC từ khai báo hợp đồng, sinh mã, hiện thực máy chủ đến gọi từ máy khách. Unary phù hợp với phép tính và chấm một bài nộp; server streaming phù hợp với bảng cửu chương được gửi từng dòng. REST/JSON thích hợp cho API bên ngoài trong bài này, còn gRPC/Protobuf phục vụ giao tiếp nội bộ. Deadline, mã trạng thái và kiểm tra dữ liệu đầu vào giúp hệ thống phản hồi lỗi rõ ràng hơn. BT1 minh họa cách lưu kết quả và tra cứu lịch sử chấm bài theo từng sinh viên.

## 12. Tự kiểm tra trước khi nộp

- Build cả hai solution, bảo đảm không có lỗi.
- Xác nhận CalcGrpc đủ bốn phép tính, streaming và bài luyện tập A – Sqrt.
- Đối chiếu các ảnh với kết quả thực tế; sửa ảnh ca 503 và tên file ảnh nếu cần.
- Kiểm thử đủ sáu yêu cầu trong `requests.http`.
- Nếu có bộ kiểm thử của giảng viên, chạy `dotnet run KichBanTest.cs` trong thư mục `KiemThu` theo hướng dẫn ở slide 63.
- Kiểm tra tối thiểu tám commit, không đưa `bin/` và `obj/` lên Git.
- Tạo một Pull Request với tiêu đề `Bai5 - DTC245200120 - Nguyễn Duy Trường`, chỉ thay đổi thư mục được giao.

**Tài liệu tham khảo:** Slide Bài 5 – gRPC, môn Phát triển ứng dụng phân tán, TS. Dương Thu Mây, trang 30–63.
