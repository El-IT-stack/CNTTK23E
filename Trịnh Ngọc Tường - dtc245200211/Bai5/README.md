# Bài 5 — Giao tiếp bằng gRPC

Sinh viên **Trịnh Ngọc Tường** · MSSV **dtc245200211**

Học phần **Phát triển ứng dụng phân tán** · Giảng viên **TS. Dương Thu Mây**

## 1. Cấu trúc bài nộp

```text
Bai5/
├── README.md
├── anh/                              # Ảnh minh chứng
├── CalcGrpc/
│   ├── CalcGrpc.slnx
│   └── src/
│       ├── CalcGrpcService/           # gRPC, cổng 5200
│       └── CalcGrpcClient/            # Console
└── GrpcSubmissionSystem/
    ├── GrpcSubmissionSystem.slnx
    ├── requests.http                 # 11 ca REST
    └── src/
        ├── Grading.GrpcService/       # gRPC, cổng 5101
        ├── Submission.GrpcApi/        # REST, cổng 5000
        └── Submission.GrpcClient/     # Console và kiểm tra BT1
```

Yêu cầu .NET SDK 10 và kết nối NuGet khi khôi phục gói lần đầu. Các lệnh bên dưới chạy từ thư mục `Bai5`. Dừng tiến trình đang chạy bằng Ctrl+C trước khi build lại để tránh khóa file đầu ra.

## 2. Phần 2 — CalcGrpc

### Thiết kế

| Câu hỏi | Cách thực hiện |
| --- | --- |
| Ai gọi ai? | Console gọi CalcGrpcService tại cổng 5200. |
| Có những RPC nào? | Add, Subtract, Multiply, Divide, Sqrt là unary. MultiplicationTable và Countdown là server streaming. |
| Dữ liệu vào và ra? | Bốn phép tính dùng CalcRequest/CalcReply. Bảng cửu chương dùng TableRequest/TableRow. Sqrt và Countdown có message riêng trong hợp đồng. |
| Xử lý lỗi và thời gian? | Chia cho 0, căn số âm, bảng ngoài 1–9 và độ trễ âm trả InvalidArgument. Client thử deadline và token hủy. Server truyền CancellationToken vào Task.Delay. |
| Kết nối thế nào? | Kestrel dùng HTTP/2. Console tạo GrpcChannel rồi gọi CalculatorClient. |

Hai project dùng chung [calculator.proto](CalcGrpc/src/CalcGrpcService/Protos/calculator.proto). Grpc.Tools sinh message cho cả hai phía. `GrpcServices="Server"` sinh CalculatorBase để server kế thừa, `GrpcServices="Client"` sinh CalculatorClient để gọi RPC. Số thứ tự trường là định danh trên dây và cần giữ ổn định khi sửa hợp đồng.

### Chạy chương trình

```powershell
dotnet build CalcGrpc/CalcGrpc.slnx
dotnet run --project CalcGrpc/src/CalcGrpcService --no-launch-profile --urls http://localhost:5200
```

Mở terminal thứ hai.

```powershell
dotnet run --project CalcGrpc/src/CalcGrpcClient -- http://localhost:5200
```

Kết quả kiểm tra gồm Add = 30, Subtract = 7, Multiply = 56, Divide = 25 và Sqrt(16) = 4. Bảng 7 nhận đủ 10 dòng. Bảng 9 nhận 4 dòng trước DeadlineExceeded trong lần chạy kiểm tra. Countdown(5) với deadline 2,5 giây nhận 5, 4, 3 rồi DeadlineExceeded. Số dòng trước deadline có thể dao động theo lịch thực thi.

### Kiểm thử và phá thử

| Thao tác | Dự đoán | Kết quả chạy | Giải thích |
| --- | --- | --- | --- |
| Divide(10, 0) | InvalidArgument | InvalidArgument | Server kiểm tra số chia. |
| Add với deadline quá khứ | DeadlineExceeded | DeadlineExceeded | Hạn chót đã hết khi bắt đầu gọi. |
| Hủy token trước khi gọi Add | Cancelled | Cancelled | Lời gọi nhận token đã hủy. |
| Bảng 9, mỗi dòng 200 ms, deadline 700 ms | Khoảng 4 dòng rồi hết hạn | 4 dòng rồi DeadlineExceeded | Dòng đầu được gửi ngay. |
| Sqrt(-4) | InvalidArgument | InvalidArgument | Kiểm tra miền giá trị trước khi tính căn. |
| Bảng 10 | InvalidArgument | InvalidArgument | Server chỉ chấp nhận bảng 1–9. |

Luyện tập C trang 45 có các đáp án lần lượt là Unimplemented, Cancelled, Unknown và Unavailable. Đây là đáp án lý thuyết cho bốn tình huống trên slide.

## 3. Phần 3 — EduSubmit

### Năm câu hỏi thiết kế

| Câu hỏi | Cách thực hiện |
| --- | --- |
| Ai gọi ai? | Máy khách gửi JSON vào Submission.GrpcApi ở cổng 5000. API gọi Grading.GrpcService ở cổng 5101 rồi trả JSON. |
| Chọn RPC nào? | GradeSubmission là unary vì mỗi bài nhận một kết quả. GetSubmissionHistory là unary trả danh sách bản ghi của một sinh viên. |
| Thông điệp nào? | Yêu cầu chấm chứa submission_id, assignment_id, student_id, answer_text. Phản hồi chứa submission_id, score, feedback, grader. Lịch sử dùng HistoryRequest, HistoryReply và repeated GradeRecord. |
| Xử lý lỗi và thời gian? | Deadline 3 giây. API chuyển RpcException thành HTTP 503. Token hủy HTTP truyền xuống lời gọi gRPC. Mã sinh viên trống bị từ chối với HTTP 400. Thiếu answerText được chuyển thành chuỗi rỗng và chấm 3 điểm. |
| Kết nối thế nào? | GradingUrl lấy từ appsettings.json, mặc định cổng 5101. GrpcChannel và GradingServiceClient được đăng ký singleton trong DI. |

Hợp đồng dùng chung là [grading.proto](GrpcSubmissionSystem/src/Grading.GrpcService/Protos/grading.proto). Dịch vụ chấm sinh mã Server, API và console sinh mã Client.

REST ở cổng 5000 phục vụ máy khách ngoài bằng JSON. gRPC ở cổng 5101 phục vụ lời gọi nội bộ bằng HTTP/2 và Protobuf. API đóng vai trò chuyển đổi dữ liệu giữa hai giao thức.

### Cách chạy

```powershell
dotnet build GrpcSubmissionSystem/GrpcSubmissionSystem.slnx
```

Mở ba terminal và chạy lần lượt.

```powershell
dotnet run --project GrpcSubmissionSystem/src/Grading.GrpcService --no-launch-profile --urls http://localhost:5101
```

```powershell
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcApi --no-launch-profile --urls http://localhost:5000
```

```powershell
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcClient -- http://localhost:5101
```

Dùng REST Client trong VS Code mở [requests.http](GrpcSubmissionSystem/requests.http) và chọn Send Request ở từng ca. Ca 6 yêu cầu dừng dịch vụ chấm trước khi gửi, sau đó chạy lại dịch vụ. Console gọi gRPC trực tiếp, đo số byte, đọc lịch sử và kiểm tra mã sinh viên rỗng.

### Quy tắc chấm và BT1

Câu trả lời được Trim trước khi đo độ dài. Dưới 12 ký tự nhận 3 điểm, từ 12 nhận 6, từ 40 nhận 8 và từ 80 nhận 10.

API cấp mã tăng dần từ 1001 bằng Interlocked.Increment. GradeStore được đăng ký singleton, dùng khóa để đọc và ghi an toàn. Mỗi lần chấm thêm một GradeRecord, thời điểm UTC được lưu dưới dạng chuỗi ISO 8601.

GetSubmissionHistory lọc đúng student_id. Sinh viên chưa có bản ghi nhận danh sách rỗng. Mã sinh viên rỗng nhận InvalidArgument. Lịch sử trong bộ nhớ mất khi dịch vụ chấm khởi động lại.

Console chấm trực tiếp bài 1001 trước khi đọc lịch sử. Bản ghi này được thêm vào lịch sử cùng các bài gửi qua REST, nên mã 1001 có thể xuất hiện nhiều lần trong demo.

### Đo JSON và Protobuf

Số đo thực tế từ console với câu trả lời mẫu trong mã nguồn.

| Thông điệp | JSON UTF-8 | Protobuf cộng 5 byte đầu khung gRPC |
| --- | ---: | ---: |
| Yêu cầu | 134 B | 79 B |
| Phản hồi | 127 B | 84 B |
| Tổng | 261 B | 163 B |

Protobuf mã hóa trường bằng số thứ tự nên giảm phần tên trường của JSON. Các giá trị trên đo nội dung thông điệp theo cách tính trong slide. Việc đánh giá lưu lượng mạng đầy đủ cần tính thêm header và khung HTTP/2. Kích thước nhỏ hơn cũng cần được đánh giá cùng độ trễ, số lời gọi và môi trường mạng.

### Kiểm thử và phá thử

| Thao tác | Dự đoán | Kết quả | Giải thích |
| --- | --- | --- | --- |
| GET / | 200 | 200 | API trả lời chào. |
| Chấm các câu trả lời dài 2, 12, 40, 80 ký tự | 3, 6, 8, 10 điểm | Đúng cả bốn ngưỡng | Quy tắc tính sau Trim. |
| Thiếu answerText | 200, 3 điểm | 200, 3 điểm | API dùng chuỗi rỗng thay null. |
| JSON sai cú pháp | 400 | 400 | Lỗi đọc dữ liệu trước khi gọi gRPC. |
| Content-Type text/plain | 415 | 415 | Endpoint cần JSON. |
| GET /api/submissions | 405 | 405 | Endpoint được đăng ký bằng MapPost. |
| Dịch vụ chấm không kết nối được | 503, Unavailable hoặc DeadlineExceeded | 503, DeadlineExceeded khi kiểm tra cổng không phản hồi | API bắt RpcException, deadline giới hạn thời gian chờ 3 giây. |
| Thiếu studentId | 400 | 400 | API kiểm tra mã sinh viên. |
| Đọc lịch sử SV001 sau khi gửi cả SV001 và SV002 | Chỉ có SV001 | Chỉ có SV001 | Kho lọc theo student_id. |
| Đọc lịch sử với mã rỗng | InvalidArgument | InvalidArgument | Server kiểm tra đầu vào. |

Ảnh phá thử do sinh viên chụp gồm các ca sai địa chỉ, JSON hỏng, Content-Type, HTTP method, HTTP/1.1 và cấu hình sinh mã. Dự đoán được ghi theo hướng dẫn trước khi thực hiện từng ca.

## 4. Ảnh minh chứng

| Nội dung | Ảnh |
| --- | --- |
| CalcGrpc tạo solution và sinh mã | [Bước 1](anh/anh_buoc1_P2.png), [bước 2–3](anh/anh_buoc2+3_p2.png) |
| CalcGrpc unary và streaming | [Unary](anh/anh_buoc6_P2.png), [streaming](anh/anh_buoc8_P2.png) |
| EduSubmit tạo solution, hợp đồng và chạy server | [Bước 1](anh/anh_buoc1_P3.png), [bước 2](anh/anh_buoc2_P3.png), [bước 3](anh/anh_buoc3_P3.png) |
| API và endpoint nộp bài | [Bước 4](anh/anh_buoc4_P3.png), [bước 5](anh/anh_buoc5_P3.png) |
| Gửi bài qua REST | [Ca 1](anh/anh_buoc6.1_P3.png), [ca 2](anh/anh_buoc6.2_P3.png), [ca 3](anh/anh_buoc6.3_P3.png) |
| Console và bảng byte | [Bước 7](anh/anh_buoc7_P3.png) |
| Phá thử | [Ca 1](anh/anh_buoc8.1_P3.png), [ca 2](anh/anh_buoc8.2_P3.png), [ca 3](anh/anh_buoc8.3_P3.png), [ca 4](anh/anh_buoc8.4_P3.png), [ca 5](anh/anh_buoc8.5_P3.png), [ca 6](anh/anh_buoc8.6_P3.png), [ca 7](anh/anh_buoc8.7_P3.png) |
| BT1 lấy lịch sử và kiểm tra lỗi | [BT1](anh/anh_BT1.png) |

## 5. Rà soát trước khi nộp

Hai solution đã build được. CalcGrpc build có 0 lỗi, 0 cảnh báo. EduSubmit build riêng thư mục đầu ra có 0 lỗi và cảnh báo NU1900 do môi trường không truy cập được dữ liệu kiểm tra lỗ hổng NuGet. Lần build vào thư mục mặc định gặp khóa file vì API đang chạy, cần dừng tiến trình trước khi build lại.

Đã chạy console CalcGrpc, console EduSubmit, các ca REST và kiểm tra lọc lịch sử. Các file bin/ và obj/ được gitignore loại khỏi bài nộp. Bộ KichBanTest.cs của lớp chưa có trong thư mục được cung cấp để chạy đối chiếu.

Các bài mở rộng BT2, BT3 và BT4 có thể thực hiện thêm theo slide. Bài cuối chương đã hiện thực trong mã nguồn hiện tại là BT1.

Mã nguồn được chia thành các commit theo nhóm công việc để nộp trên nhánh `bai5-dtc245200211`. Tên PR là `Bai5 - DTC245200211 - Trịnh Ngọc Tường`. Các commit được tạo khi tổng hợp bài nộp từ mã đã hoàn thành.
