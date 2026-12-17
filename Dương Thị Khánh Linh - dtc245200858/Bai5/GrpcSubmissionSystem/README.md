\# GRPC SUBMISSION SYSTEM



\*\*Sinh viên:\*\* Dương Thị Khánh Linh  

\*\*MSSV:\*\* dtc245200858  

\*\*Môn học:\*\* Phát triển ứng dụng phân tán  

\*\*Bài:\*\* Bài 5 – gRPC



\---



\## 1. Giới thiệu



GrpcSubmissionSystem là hệ thống tiếp nhận bài nộp và chấm điểm bằng gRPC.



Hệ thống sử dụng REST API làm giao diện tiếp nhận yêu cầu từ bên ngoài. REST API chuyển yêu cầu đến Grading gRPC Service để xử lý và nhận kết quả chấm điểm.



Các chức năng chính:



\- Tiếp nhận bài nộp qua REST API.

\- Chấm điểm bài nộp bằng gRPC.

\- Xem lịch sử chấm bài theo mã sinh viên.

\- Theo dõi kết quả chấm bài mới theo thời gian thực bằng Server Streaming.

\- So sánh kích thước dữ liệu JSON và Protobuf.



\## 2. Công nghệ sử dụng



\- C# và .NET 10.

\- ASP.NET Core Minimal API.

\- gRPC.

\- Protocol Buffers (Protobuf).

\- Signal/Streaming communication qua gRPC Server Streaming.

\- HTTP và JSON.

\- Visual Studio Code.

\- PowerShell.



\## 3. Cấu trúc dự án



```text

GrpcSubmissionSystem/

│

├── GrpcSubmissionSystem.slnx

├── .gitignore

├── README.md

├── requests.http

│

└── src/

&#x20;   ├── Grading.GrpcService/

&#x20;   │   ├── Protos/

&#x20;   │   │   └── grading.proto

&#x20;   │   ├── Services/

&#x20;   │   │   └── GradingService.cs

&#x20;   │   └── Program.cs

&#x20;   │

&#x20;   ├── Submission.GrpcApi/

&#x20;   │   └── Program.cs

&#x20;   │

&#x20;   └── Submission.GrpcClient/

&#x20;       └── Program.cs

```



\## 4. Kiến trúc hệ thống



Hệ thống gồm 3 thành phần:



\### 4.1. Submission.GrpcApi



REST API tiếp nhận yêu cầu từ client thông qua HTTP.



Endpoint:



\- `GET /`: kiểm tra API hoạt động.

\- `POST /api/submissions`: tiếp nhận bài nộp và gọi gRPC để chấm điểm.



REST API kiểm tra dữ liệu đầu vào, gọi GradingService và trả kết quả cho client.



\### 4.2. Grading.GrpcService



Đây là dịch vụ gRPC chịu trách nhiệm chấm điểm.



Các chức năng:



\- `GradeSubmission`: chấm điểm bài nộp.

\- `GetSubmissionHistory`: lấy lịch sử chấm bài của sinh viên.

\- `WatchSubmissions`: gửi kết quả chấm bài mới theo thời gian thực bằng Server Streaming.



\### 4.3. Submission.GrpcClient



Client gọi trực tiếp đến Grading gRPC Service để:



\- Gửi bài nộp và nhận điểm.

\- Truy vấn lịch sử chấm bài.

\- Theo dõi kết quả chấm bài mới của một sinh viên.



\## 5. Luồng xử lý dữ liệu



\### 5.1. Luồng REST API và gRPC



1\. Client gửi bài nộp đến REST API.

2\. REST API kiểm tra dữ liệu.

3\. REST API chuyển yêu cầu thành thông điệp gRPC.

4\. Grading gRPC Service tiếp nhận và chấm điểm.

5\. gRPC Service trả kết quả cho REST API.

6\. REST API trả kết quả dạng JSON cho client.



\### 5.2. Luồng GetSubmissionHistory



1\. Client gửi mã sinh viên.

2\. Grading gRPC Service tìm lịch sử chấm bài.

3\. Server trả danh sách kết quả đã chấm.

4\. Client hiển thị lịch sử.



\### 5.3. Luồng WatchSubmissions



1\. Client đăng ký theo dõi bằng mã sinh viên.

2\. Server tạo luồng theo dõi riêng cho sinh viên.

3\. Khi có bài mới được chấm, server gửi kết quả vào luồng tương ứng.

4\. Client nhận kết quả theo thời gian thực.

5\. Khi client hủy theo dõi, server kết thúc luồng và giải phóng đăng ký.



\## 6. Cách chạy dự án



Yêu cầu: đã cài đặt .NET SDK 10.



Mở PowerShell tại thư mục `GrpcSubmissionSystem`.



\### Bước 1: Build solution



```powershell

dotnet build

```



\### Bước 2: Chạy Grading gRPC Service



Mở terminal thứ nhất:



```powershell

dotnet run --project "src\\Grading.GrpcService" --urls http://localhost:5101

```



\### Bước 3: Chạy Submission REST API



Mở terminal thứ hai:



```powershell

dotnet run --project "src\\Submission.GrpcApi" --urls http://localhost:5000

```



\### Bước 4: Chạy gRPC Client



Mở terminal thứ ba:



```powershell

dotnet run --project "src\\Submission.GrpcClient"

```



\## 7. Kiểm thử REST API



Sử dụng file `requests.http` để kiểm thử các endpoint.



| STT | Nội dung kiểm thử | Kết quả |

|---|---|---|

| 1 | GET kiểm tra API | HTTP 200 |

| 2 | Gửi bài nộp hợp lệ | HTTP 200 |

| 3 | Gửi bài nộp ngắn | HTTP 200 |

| 4 | Gửi bài nộp mức trung bình | HTTP 200 |

| 5 | Gửi bài nộp dài | HTTP 200 |

| 6 | AnswerText rỗng | HTTP 400 |

| 7 | AnswerText chỉ có dấu cách | HTTP 400 |



Kết quả kiểm thử thực tế: 7/7 request đạt kết quả mong đợi.



\## 8. So sánh JSON và Protobuf



Trong chương trình gRPC Client, hệ thống thực hiện tuần tự hóa cùng một yêu cầu để so sánh kích thước dữ liệu.



Kết quả đo được trong lần chạy kiểm thử:



| Định dạng | Kích thước |

|---|---:|

| JSON | 118 bytes |

| Protobuf | 58 bytes |



Protobuf có kích thước nhỏ hơn JSON trong lần kiểm thử này. Điều này giúp giảm lượng dữ liệu truyền tải trong giao tiếp giữa các dịch vụ.



\## 9. Xử lý lỗi và kiểm thử lỗi



| STT | Tình huống | Cách xử lý | Kết quả mong đợi |

|---|---|---|---|

| 1 | AnswerText rỗng | Kiểm tra dữ liệu đầu vào | HTTP 400 |

| 2 | AnswerText chỉ có khoảng trắng | Sử dụng IsNullOrWhiteSpace | HTTP 400 |

| 3 | gRPC Service không khả dụng | Bắt RpcException | HTTP 503 |

| 4 | Thiếu StudentId khi theo dõi | Kiểm tra và trả InvalidArgument | gRPC InvalidArgument |

| 5 | Client hủy luồng theo dõi | Hủy đọc luồng và gỡ đăng ký | Kết thúc theo dõi |



\## 10. Các chức năng đã hoàn thành



\- \[x] Xây dựng Grading gRPC Service.

\- \[x] Xây dựng Submission REST API.

\- \[x] Xây dựng Submission gRPC Client.

\- \[x] Chấm điểm bài nộp qua gRPC.

\- \[x] BT1 – GetSubmissionHistory.

\- \[x] BT2 – WatchSubmissions bằng Server Streaming.

\- \[x] Build solution thành công.

\- \[x] Kiểm thử gRPC Client.

\- \[x] Kiểm thử 7 request REST API.

\- \[x] So sánh kích thước JSON và Protobuf.



\## 11. Kết luận



Dự án đã xây dựng được hệ thống tiếp nhận và chấm điểm bài nộp sử dụng REST API kết hợp gRPC.



Thông qua bài thực hành, sinh viên hiểu được cách định nghĩa dịch vụ bằng Protocol Buffers, triển khai gRPC Unary, Server Streaming và tích hợp gRPC với REST API.



Hệ thống đã được build và kiểm thử các chức năng chính.

