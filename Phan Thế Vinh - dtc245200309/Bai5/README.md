# Bài 5: Lập trình dịch vụ gRPC với .NET 10

Thư mục thực hành gồm 2 solution:
- `CalcGrpc/`: Dịch vụ máy tính gRPC minh họa Unary RPC, Server Streaming RPC, `RpcException`, `Deadline` và `CancellationToken`.
- `GrpcSubmissionSystem/`: Hệ thống nộp và chấm bài `EduSubmit` kết hợp REST API (`Submission.GrpcApi`, cổng `5000`), dịch vụ chấm bài gRPC nội bộ (`Grading.GrpcService`, cổng `5101`), và Console Client (`Submission.GrpcClient`).

---

## Phần 1: Trả lời 5 câu hỏi thiết kế gRPC cho EduSubmit

1. **Ranh giới (Boundary):**
   - Tách hệ thống thành `Submission.GrpcApi` (hướng máy khách, REST/JSON trên HTTP/1.1 cổng `5000`) và `Grading.GrpcService` (nội bộ, gRPC trên HTTP/2 cổng `5101`).
   - Máy khách bên ngoài (trình duyệt, Postman/REST Client, ứng dụng di động) chỉ giao tiếp qua REST API, không gọi trực tiếp dịch vụ chấm bài nội bộ.
2. **Thủ tục (RPC):**
   - Thiết kế `GradingService` với 2 thủ tục Unary RPC:
     - `GradeSubmission (GradeSubmissionRequest) returns (GradeSubmissionReply)`: gửi bài nộp và nhận kết quả chấm ngay.
     - `GetSubmissionHistory (HistoryRequest) returns (HistoryReply)`: tra cứu danh sách lịch sử các bài đã chấm theo `student_id`.
3. **Thông điệp (Messages & Protobuf):**
   - Chuẩn hóa hợp đồng trong `grading.proto` (`syntax = "proto3"`, `package edusubmit.grading;`, `option csharp_namespace = "EduSubmit.Grpc";`) với các message `GradeSubmissionRequest`, `GradeSubmissionReply`, `HistoryRequest`, `HistoryReply`, `GradeRecord`.
   - Mỗi trường gắn số thứ tự (field tag `= 1`, `= 2`, ...) cố định để đảm bảo tương thích dữ liệu nhị phân giữa các dịch vụ.
4. **Lỗi & thời gian (Error Handling & Deadline):**
   - Phía gRPC Server dùng `RpcException` với `StatusCode.InvalidArgument` khi dữ liệu đầu vào không hợp lệ (ví dụ `student_id` rỗng).
   - Phía `Submission.GrpcApi` đặt `deadline: DateTime.UtcNow.AddSeconds(3)` cho mỗi lời gọi gRPC để tránh treo request; khi bắt được `RpcException` thì ánh xạ sang HTTP `400 Bad Request` (nếu `InvalidArgument`) hoặc `503 Service Unavailable` (khi dịch vụ chấm bài ngừng hoạt động/quá hạn).
5. **Kết nối (Connection & Channel):**
   - `Submission.GrpcApi` đăng ký `GrpcChannel` và `GradingService.GradingServiceClient` ở vòng đời **Singleton** trong DI để tái sử dụng một kết nối HTTP/2 duy nhất (hỗ trợ multiplexing nhiều request song song), tránh chi phí tạo mới socket/kết nối cho mỗi HTTP request.

---

## Phần 2: Giải thích kỹ thuật

### 1. Vì sao dùng `GrpcServices="Server"` và `GrpcServices="Client"`?
- Trong `Grading.GrpcService.csproj`, khai báo `<Protobuf Include="Protos\grading.proto" GrpcServices="Server" />` để `Grpc.Tools` chỉ sinh lớp trừu tượng phía Server (`GradingService.GradingServiceBase`) phục vụ việc override và cài đặt logic xử lý.
- Trong `Submission.GrpcApi.csproj` và `Submission.GrpcClient.csproj`, khai báo `<Protobuf Include="..\Grading.GrpcService\Protos\grading.proto" GrpcServices="Client" />` để `Grpc.Tools` chỉ sinh lớp stub phía Client (`GradingService.GradingServiceClient`) và các lớp message DTO, giúp giảm mã thừa và đúng vai trò bên gọi dịch vụ.

### 2. Phân biệt API hướng máy khách (REST cổng 5000) và API nội bộ (gRPC cổng 5101)
| Tiêu chí | API hướng máy khách (`Submission.GrpcApi` - cổng 5000) | API nội bộ (`Grading.GrpcService` - cổng 5101) |
|---|---|---|
| **Giao thức & Định dạng** | REST / JSON qua HTTP/1.1 | gRPC / Protocol Buffers (nhị phân) qua HTTP/2 |
| **Đối tượng sử dụng** | Người dùng cuối, trình duyệt, ứng dụng ngoài, `requests.http` | Các dịch vụ nội bộ trong cùng hệ thống (`Submission.GrpcApi`, `Submission.GrpcClient`) |
| **Vai trò** | Tiếp nhận yêu cầu, kiểm tra hợp lệ đầu vào (validation), gọi gRPC và chuyển đổi lỗi sang HTTP status code | Thực thi nghiệp vụ lõi (chấm điểm, lưu lịch sử), tối ưu thông lượng và độ trễ thấp |

### 3. So sánh kích thước gói tin JSON vs Protobuf
Khi gửi cùng một `GradeSubmissionRequest` từ `Submission.GrpcClient`:

| Định dạng | Kích thước (bytes) | Thành phần cấu thành |
|---|---|---|
| **JSON** | **134 B** | Chuỗi UTF-8 chứa đầy đủ tên thuộc tính (`"assignmentId"`, `"studentId"`, `"answerText"`...), dấu ngoặc `{}`, dấu `:`, `""` và dấu `,` |
| **Protobuf (gRPC)** | **79 B** | `74 B` payload nhị phân + `5 B` gRPC frame header |

**Giải thích nguyên nhân:** Protobuf mã hóa nhị phân, thay thế toàn bộ tên trường văn bản dài dòng bằng mã định danh số nguyên (field tag + wire type chỉ tốn 1–2 byte/trường) và bỏ qua các trường mang giá trị mặc định (như `submissionId = 0`). Nhờ vậy, kể cả khi cộng thêm 5 byte gRPC frame header, kích thước truyền tải vẫn giảm khoảng **41%** so với JSON.

### 4. Lỗi thiếu `answerText` trong JSON gây `ArgumentNullException` và cách khắc phục
- **Nguyên nhân:** Trong C#, các thuộc tính kiểu `string` của lớp message sinh từ Protobuf không cho phép gán giá trị `null`; setter sẽ ném `ArgumentNullException` nếu nhận `null`. Khi client gửi JSON thiếu trường `answerText` (hoặc `"answerText": null`), model binding của ASP.NET Core gán `dto.AnswerText = null`, dẫn đến crash khi tạo `GradeSubmissionRequest`.
- **Cách khắc phục:** Tại endpoint `POST /api/submissions` trong `Submission.GrpcApi/Program.cs`, kiểm tra `if (string.IsNullOrWhiteSpace(dto.AnswerText))` ngay trước khi khởi tạo `GradeSubmissionRequest` và trả về **HTTP `400 Bad Request`** với thông báo lỗi rõ ràng.

---

## Phần 3: Bảng Phá thử

| Thao tác | Dự đoán trước khi chạy | Kết quả thật | Giải thích |
|---|---|---|---|
| **1. Mở `http://localhost:5101` (`Grading.GrpcService`) bằng trình duyệt** | Trình duyệt hiển thị thông báo đang chạy hoặc lỗi giao thức HTTP/2 | Trình duyệt hiển thị `"Grading.GrpcService dang chay."` (nếu hỗ trợ HTTP/2 cleartext) hoặc lỗi giao thức `ERR_HTTP2_INADEQUATE_TRANSPORT_SECURITY` / không kết nối được với HTTP/1.1 | Kestrel ở cổng `5101` bị ép dùng `Protocols: "Http2"` không TLS (h2c); trình duyệt thường không đàm phán h2c trực tiếp như `GrpcChannel`. |
| **2. Xóa cấu hình `"Protocols": "Http2"` trong `appsettings.json` của Kestrel** | Khi chạy client gRPC sẽ lỗi kết nối HTTP/2 | Client gọi gRPC không TLS tới `http://localhost:...` gặp lỗi `StatusCode=Internal` / `HTTP/2` negotiation failed | Mặc định Kestrel với HTTP không mã hóa (`http://`) chỉ bật `Http1`, cần `Http2` rõ ràng để phục vụ gRPC cleartext (h2c). |
| **3. Tắt `Grading.GrpcService` (cổng 5101) rồi gọi `POST /api/submissions` (cổng 5000)** | API cổng 5000 không gọi được gRPC và trả về lỗi 503 | API bắt `RpcException` (`StatusCode=Unavailable`) và trả về **HTTP `503 Service Unavailable`** | `Submission.GrpcApi` đã bọc lời gọi `GradeSubmissionAsync` trong `try-catch (RpcException)` và ánh xạ thành mã HTTP 503. |
| **4. Đổi số thứ tự trường (field tag) trong `.proto` chỉ ở 1 phía (vd: `answer_text = 4` thành `= 5`)** | Dữ liệu bị sai lệch hoặc mất trường dù tên trường giữ nguyên | Server nhận `AnswerText` rỗng (chấm 3 điểm) vì đọc sai field tag | Protobuf định danh trường hoàn toàn bằng **số thứ tự (field tag)** trên dây truyền, không dùng tên trường. |
| **5. Đổi tên trường trong `.proto` ở 1 phía (giữ nguyên số thứ tự và kiểu)** | Phải sửa code C# ở phía đổi tên để biên dịch, nhưng truyền nhận vẫn khớp dữ liệu | Sau khi cập nhật tên thuộc tính C# tương ứng, dữ liệu truyền qua gRPC vẫn chính xác 100% | Trên đường truyền nhị phân chỉ mang field tag (`1, 2, 3, 4`), tên trường chỉ dùng để sinh mã C# cục bộ. |

---

## Phần 4: Hướng dẫn chạy và ảnh minh chứng

### 1. Chạy `CalcGrpc`
```powershell
# Terminal 1: Chạy gRPC Server (cổng 5200)
cd D:\Code_demo\bai5\CalcGrpc
dotnet run --project src/CalcGrpcService

# Terminal 2: Chạy gRPC Client
cd D:\Code_demo\bai5\CalcGrpc
dotnet run --project src/CalcGrpcClient
```

### 2. Chạy `GrpcSubmissionSystem`
```powershell
# Terminal 1: Chạy Grading.GrpcService (cổng 5101)
cd D:\Code_demo\bai5\GrpcSubmissionSystem
dotnet run --project src/Grading.GrpcService

# Terminal 2: Chạy Submission.GrpcApi (cổng 5000)
cd D:\Code_demo\bai5\GrpcSubmissionSystem
dotnet run --project src/Submission.GrpcApi

# Terminal 3: Chạy Submission.GrpcClient (kiểm thử gRPC trực tiếp & so sánh JSON vs Protobuf)
cd D:\Code_demo\bai5\GrpcSubmissionSystem
dotnet run --project src/Submission.GrpcClient
```
- Mở `GrpcSubmissionSystem/requests.http` bằng extension REST Client trong VS Code để gửi lần lượt 6 ca test (và ca xem lịch sử BT1).

### 3. Ảnh minh chứng
- Kết quả chạy `CalcGrpc`:
  ![CalcGrpc](image/calc-grpc.png)
- Kết quả chạy `GrpcSubmissionSystem` (`EduSubmit` gRPC & REST):
  ![EduSubmit gRPC](image/edusubmit-grpc.png)

