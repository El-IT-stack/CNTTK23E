# BÀI 5: GIAO TIẾP GIỮA CÁC DỊCH VỤ VỚI gRPC VÀ PROTOCOL BUFFERS

## CalcGrpc & EduSubmit

* **Sinh viên thực hiện:** Bế Thị Thu Uyên

* **Mã sinh viên:** DTC245200078

* **Lớp:** CNTT K23E

## 1. Giới thiệu

Bài thực hành tìm hiểu và triển khai cơ chế giao tiếp giữa các dịch vụ sử dụng gRPC và Protocol Buffers trong ASP.NET Core.

Bài thực hành gồm hai phần:

* **CalcGrpc:** Xây dựng dịch vụ tính toán sử dụng gRPC.

* **EduSubmit:** Xây dựng hệ thống nộp bài và chấm điểm, kết hợp REST API với gRPC.

## 2. Công nghệ sử dụng

* C# / .NET

* ASP.NET Core

* gRPC

* Protocol Buffers

* HTTP/2

* REST API

* JSON

* Visual Studio / Visual Studio Code

## 3. Hướng dẫn cài đặt và chạy chương trình

### 3.1. Phần 1 – CalcGrpc

**Cửa sổ 1: Chạy máy chủ gRPC (cổng 5100)**

```
cd CalcGrpc
dotnet run --project src/CalcGrpcService --urls http://localhost:5100

```

**Cửa sổ 2: Chạy máy khách**

```
cd CalcGrpc
dotnet run --project src/CalcGrpcClient

```

### 3.2. Phần 2 – EduSubmit (GrpcSubmissionSystem)

**Cửa sổ 1: Chạy dịch vụ chấm điểm (cổng 5101)**

```
cd GrpcSubmissionSystem
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101

```

**Cửa sổ 2: Chạy API tiếp nhận bài nộp (cổng 5000)**

```
cd GrpcSubmissionSystem
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000

```

**Cửa sổ 3: Chạy máy khách kiểm thử**

```
cd GrpcSubmissionSystem
dotnet run --project src/Submission.GrpcClient

```

Ngoài ra, có thể gửi yêu cầu kiểm thử REST API tới:

```
http://localhost:5000/api/submissions

```

## 4. Nội dung thực hành CalcGrpc

### 4.1. Chức năng

* Xây dựng hợp đồng giao tiếp `calculator.proto`.

* Sinh mã tự động từ Protocol Buffers.

* Cài đặt `CalculatorService`.

* Thực hiện các phép tính bằng gRPC (`Add`, `Divide`).

* Kiểm tra lỗi khi chia cho 0.

* Triển khai Unary RPC.

* Cấu hình Kestrel sử dụng giao thức HTTP/2.

### 4.2. Kết quả

Ứng dụng thực hiện giao tiếp giữa máy khách và máy chủ thông qua gRPC. Các trường hợp lỗi (như chia cho 0) được xử lý bằng `RpcException` với mã trạng thái `InvalidArgument`.

## 5. Nội dung thực hành EduSubmit

### 5.1. Kiến trúc hệ thống

Hệ thống gồm 3 project:

| Project | Chức năng | 
| ----- | ----- | 
| Grading.GrpcService | Dịch vụ chấm điểm nội bộ bằng gRPC | 
| Submission.GrpcApi | API biên tiếp nhận bài nộp bằng REST | 
| Submission.GrpcClient | Máy khách kiểm thử và đo kích thước gói tin | 

### 5.2. Luồng hoạt động

1. Client gửi bài nộp đến `Submission.GrpcApi`.

2. `Submission.GrpcApi` tiếp nhận và kiểm tra dữ liệu.

3. API gọi `Grading.GrpcService` thông qua gRPC.

4. Dịch vụ chấm điểm xử lý bài nộp.

5. Kết quả được gửi lại API biên.

6. API trả kết quả cho Client.

### 5.3. Các chức năng đã thực hiện

* Xây dựng hợp đồng `grading.proto`.

* Cấu hình dịch vụ gRPC.

* Xây dựng REST API tiếp nhận bài nộp.

* Gọi dịch vụ chấm điểm thông qua gRPC.

* Sử dụng Unary RPC.

* Triển khai chức năng `GradeSubmission`.

* Xử lý lỗi khi dịch vụ chấm điểm không hoạt động hoặc dữ liệu không hợp lệ.

* Ghi nhận log hoạt động của các dịch vụ.

* So sánh kích thước dữ liệu JSON và Protobuf.

## 6. Trả lời câu hỏi đặt vấn đề

### Câu 1: Hàm chấm bài chuyển sang một máy khác, có thể giữ cách gọi hàm như cũ không?

Có. Có thể sử dụng cơ chế RPC thông qua gRPC.

```
var reply = await gradingClient.GradeSubmissionAsync(req);

```

Client Stub (`GradingServiceClient`) được sinh tự động từ file `.proto`, đảm nhận việc đóng gói dữ liệu thành Protobuf, gửi qua HTTP/2 và nhận kết quả trả về.

Tuy nhiên, khi gọi qua mạng cần xử lý `RpcException` để ứng dụng hoạt động ổn định khi dịch vụ nội bộ gặp sự cố.

### Câu 2: Vì sao trình duyệt không gọi trực tiếp dịch vụ Grading.GrpcService?

Có hai lý do:

* **Khác biệt giao thức:** gRPC sử dụng HTTP/2 và Protobuf nhị phân, không phù hợp với cách truy cập trực tiếp bằng trình duyệt thông thường.

* **Bảo mật:** Dịch vụ chấm điểm là dịch vụ nội bộ, không nên công khai trực tiếp ra bên ngoài.

Vì vậy, `Submission.GrpcApi` đóng vai trò API Gateway, tiếp nhận REST/JSON rồi chuyển tiếp yêu cầu đến dịch vụ gRPC.

### Câu 3: JSON và Protobuf, bên nào có kích thước nhỏ hơn?

Protobuf có kích thước nhỏ hơn JSON.

* Request: JSON 134 byte, Protobuf 79 byte.

* Reply: JSON 127 byte, Protobuf 84 byte.

* Tổng cộng: JSON 261 byte, Protobuf 163 byte.

Protobuf chỉ bằng khoảng 62% JSON, tiết kiệm khoảng 38% kích thước dữ liệu.

## 7. Giải thích thiết kế gRPC của EduSubmit

### 7.1. Ranh giới dịch vụ

* `Submission.GrpcApi`: API biên tiếp nhận REST/JSON tại cổng 5000.

* `Grading.GrpcService`: Dịch vụ chấm điểm nội bộ tại cổng 5101.

### 7.2. Thủ tục RPC

Sử dụng thủ tục `GradeSubmission` theo dạng Unary RPC để chấm điểm từng bài nộp.

### 7.3. Thông điệp Message

**GradeSubmissionRequest:**

| Trường | Số thứ tự | 
| ----- | ----- | 
| submission_id | 1 | 
| assignment_id | 2 | 
| student_id | 3 | 
| answer_text | 4 | 

**GradeSubmissionReply:**

| Trường | Số thứ tự | 
| ----- | ----- | 
| submission_id | 1 | 
| score | 2 | 
| feedback | 3 | 
| grader | 4 | 

### 7.4. Fault Tolerance và xử lý lỗi

* Khi dịch vụ chấm điểm bị tắt hoặc sai địa chỉ cổng, API bắt `RpcException`.

* Trả về HTTP 503 Service Unavailable thay vì để ứng dụng gặp lỗi không kiểm soát.

### 7.5. Kết nối và cấu hình

Địa chỉ dịch vụ chấm điểm được cấu hình trong `appsettings.json`:

```
{
  "GradingUrl": "http://localhost:5101"
}

```

Sử dụng `GrpcChannel` và `GradingServiceClient` đăng ký dạng `AddSingleton` trong Dependency Injection để tái sử dụng kết nối HTTP/2.

## 8. So sánh kích thước JSON và Protobuf

| Thành phần | REST / JSON | gRPC / Protobuf | Tỷ lệ | 
| ----- | ----- | ----- | ----- | 
| Request | 134 byte | 79 byte | 59% | 
| Reply | 127 byte | 84 byte | 66% | 
| **Tổng cộng** | **261 byte** | **163 byte** | **62%** | 

**Giải thích:**

JSON truyền dữ liệu dưới dạng chuỗi văn bản và phải lặp lại tên các trường trong mỗi gói tin.

Ngược lại, Protocol Buffers mã hóa dữ liệu dưới dạng nhị phân, sử dụng số thứ tự trường thay vì truyền đầy đủ tên trường, giúp giảm kích thước dữ liệu khoảng 38%–41% ở phần payload.

## 9. Bảng kiểm thử phá thử (Fault Injection)

| STT | Hệ thống | Thao tác kiểm thử | Kết quả thực tế | 
| ----- | ----- | ----- | ----- | 
| 1 | CalcGrpc | Gọi `Divide(10, 0)` | `RpcException: InvalidArgument` | 
| 2 | EduSubmit | Tắt `Grading.GrpcService` (cổng 5101) rồi gửi bài qua cổng 5000 | HTTP 503 Service Unavailable | 
| 3 | EduSubmit | Đổi `GradingUrl` trong `appsettings.json` sang cổng 5999 | HTTP 503 Service Unavailable | 
| 4 | EduSubmit | Gửi JSON thiếu trường `answerText` | HTTP 500 (`ArgumentNullException`) | 
| 5 | EduSubmit | Gọi nhầm phương thức `GET /api/submissions` thay vì `POST` | HTTP 405 Method Not Allowed | 
| 6 | Cả hai | Mở trực tiếp cổng gRPC (`5100` / `5101`) bằng trình duyệt | HTTP 400 Bad Request (`HTTP/2 only`) | 
| 7 | Cả hai | Xóa cấu hình `"Protocols": "Http2"` trong Kestrel | Lỗi `HTTP_1_1_REQUIRED` (API trả 503) | 

Các trường hợp kiểm thử giúp đánh giá khả năng xử lý lỗi và đảm bảo hệ thống phản hồi phù hợp khi dịch vụ nội bộ gặp sự cố.

## 10. Ảnh minh chứng kết quả

Các ảnh minh chứng được lưu trong thư mục `Anh/`.

### 10.1. Phần 1 – CalcGrpc

* **Bước 1 – Tạo Solution (`Bước 1.png`):**
  

* **Bước 2 – Xây dựng file `calculator.proto` (`Bước 2.png`):**
  

* **Bước 3 – Cài đặt `CalculatorService` và xử lý lỗi chia 0 (`Bước 3.png`, `Bước 3 (2).png`):**
  
  

* **Bước 4 – Cấu hình Kestrel HTTP/2 cổng 5100 (`Bước 4.png`):**
  

* **Bước 5 – Viết mã máy khách `CalcGrpcClient` (`Bước 5.png`):**
  

* **Bước 6 – Máy khách gọi Unary (`Bước 6.png`):**
  

* **Bước 7 – Kiểm thử chức năng bắt lỗi chia 0 (`Bước 7.png`):**
  

### 10.2. Phần 2 – EduSubmit (GrpcSubmissionSystem)

* **Bước 1 – Tạo Solution EduSubmit (`Edu-Buoc1.png`):**
  

* **Bước 2 – Xây dựng hợp đồng `grading.proto` (`Edu-Buoc2.png`):**
  

* **Bước 4 – Cấu hình và kiểm tra dịch vụ Grading (`Edu-Buoc4.png`):**
  

* **Bước 5 – Xây dựng API biên `Submission.GrpcApi` (`Edu-Buoc5.png`):**
  

* **Bước 6 – Gửi bài nộp và nhận kết quả chấm điểm (`Edu-Buoc6.png`):**
  

* **Bước 7 – So sánh kích thước JSON và Protobuf (`Edu-Buoc7.png`):**
  

* **Bước 8 – Kiểm thử phá thử (Fault Injection):**

  * **Ca 1 – Tắt dịch vụ chấm điểm trả lỗi 503 (`Edu-Buoc8-Ca1.png`):**
    

  * **Ca 2 – Thiếu trường `answerText` trả lỗi 500 (`Edu-Buoc8-Ca2.png`):**
    

  * **Ca 3 – Gọi nhầm phương thức `GET` trả lỗi 405 (`Edu-Buoc8-Ca3.png`):**
    

## 11. Kết luận

Qua bài thực hành, em đã hiểu và triển khai được cơ chế giao tiếp giữa các dịch vụ bằng gRPC và Protocol Buffers.

Bên cạnh đó, em đã biết cách kết hợp REST API với gRPC trong kiến trúc ứng dụng phân tán, sử dụng Unary RPC và xử lý lỗi giữa các dịch vụ.

Bài thực hành cũng giúp em hiểu rõ ưu điểm của Protobuf trong việc giảm kích thước dữ liệu truyền tải so với JSON, đồng thời biết cách kiểm thử và đánh giá khả năng hoạt động của hệ thống khi xảy ra sự cố.