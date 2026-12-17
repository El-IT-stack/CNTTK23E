# Bài 5 — gRPC và EduSubmit

Ví dụ gồm hai phần: dịch vụ tính toán `CalcGrpc` và hệ thống nộp/chấm bài `EduSubmit`.

## Yêu cầu

- .NET 10 SDK.
- Mở PowerShell ở thư mục gốc repository và chuyển vào thư mục Bài 5:

```powershell
Set-Location ".\Hoàng Văn Tuấn - dtc245200758\Bai5"
```

- Các lệnh chạy project bên dưới được thực hiện từ thư mục `Bai5`.
- Chạy mỗi dịch vụ trong một terminal riêng; giữ các terminal dịch vụ mở khi chạy client.

## 1. CalcGrpc

Terminal 1 — khởi động máy chủ gRPC:

```powershell
dotnet run --project .\CalcGrpc\src\CalcGrpcService -- --urls http://localhost:5200
```

Terminal 2 — gọi các phép tính, kiểm tra lỗi/deadline/hủy và đọc server stream:

```powershell
dotnet run --project .\CalcGrpc\src\CalcGrpcClient -- http://localhost:5200
```

Dịch vụ cung cấp bốn phép tính unary (`Add`, `Subtract`, `Multiply`, `Divide`), căn bậc hai,
bảng cửu chương dạng server streaming và đếm ngược dạng server streaming. Chia cho 0,
căn số âm và tham số ngoài miền hợp lệ trả `InvalidArgument`. Client cũng minh họa
`DeadlineExceeded` và `Cancelled`.

## 2. EduSubmit

Terminal 1 — khởi động dịch vụ chấm điểm gRPC:

```powershell
dotnet run --project .\GrpcSubmissionSystem\src\Grading.GrpcService -- --urls http://localhost:5101
```

Terminal 2 — khởi động REST API:

```powershell
dotnet run --project .\GrpcSubmissionSystem\src\Submission.GrpcApi -- --urls http://localhost:5000
```

Terminal 3 — gọi trực tiếp dịch vụ gRPC và đo kích thước thông điệp:

```powershell
dotnet run --project .\GrpcSubmissionSystem\src\Submission.GrpcClient -- http://localhost:5101
```

Gửi request REST bằng VS Code REST Client, mở
`.\GrpcSubmissionSystem\requests.http`, hoặc dùng PowerShell:

```powershell
$body = '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body $body
Invoke-RestMethod -Uri http://localhost:5000/api/submissions/history/SV001
```

`Submission.GrpcApi` nhận JSON tại cổng 5000 và gọi `Grading.GrpcService` qua unary RPC
`GradeSubmission`, với deadline 3 giây. Kết quả được lưu trong bộ nhớ của dịch vụ chấm.
`GET /api/submissions/history/{studentId}` gọi RPC `GetSubmissionHistory`.

### HTTP/2 và lỗi

Hai máy chủ gRPC cấu hình Kestrel dùng HTTP/2 trong `appsettings.json`; điều này cần thiết
cho gRPC không TLS trên `http://`. REST API vẫn dùng HTTP thông thường. Lỗi đầu vào trả
HTTP 400, dịch vụ gRPC không sẵn sàng hoặc hết deadline trả HTTP 503, lỗi gRPC khác trả
HTTP 502. Nếu `answerText` bị bỏ trống, API gửi chuỗi rỗng để chấm thay vì gây lỗi 500.

## Hợp đồng Protobuf và thiết kế

- `grading.proto` định nghĩa unary `GradeSubmission`, unary `GetSubmissionHistory` và
  server-streaming `WatchSubmissions`.
- Máy chủ dùng `GrpcServices="Server"` để sinh service base; các client dùng
  `GrpcServices="Client"` để sinh client stub. Hai phía build từ cùng một file `.proto`.
- Không đổi field number đã phát hành: các field hiện tại được đánh số từ 1; RPC lịch sử
  dùng `HistoryRequest.student_id = 1`, `HistoryReply.student_id = 1` và
  `HistoryReply.records = 2`.
- API giữ giao thức REST cho client bên ngoài; gRPC là giao thức nội bộ giữa API và dịch vụ
  chấm. Deadline giới hạn thời gian chờ và lỗi RPC được chuyển thành mã HTTP phù hợp.
- `SubmissionStore` lưu lịch sử và phát kết quả mới tới các subscriber theo `studentId`.
  Thời điểm chấm được lưu theo UTC ISO 8601. Dữ liệu chỉ nằm trong bộ nhớ và sẽ mất khi
  khởi động lại dịch vụ.

## Khái niệm RPC/gRPC được minh họa

- **RPC** cho phép client gọi phương thức ở dịch vụ từ xa; gRPC dùng HTTP/2 và Protobuf
  để truyền thông điệp theo hợp đồng `.proto`.
- **Unary RPC** có một request và một response; `Add` và `GradeSubmission` là các ví dụ.
- **Server streaming** có một request và nhiều response trên cùng lời gọi; bảng cửu chương,
  `Countdown` và `WatchSubmissions` minh họa kiểu này.
- **Client stub** được sinh từ `.proto` để gọi RPC; service base được sinh cho server kế thừa.
- **Deadline**, hủy lời gọi và mã trạng thái RPC làm rõ việc xử lý timeout, cancellation và
  lỗi từ xa. Deadline không tự đảm bảo thao tác được rollback.

## Năm câu hỏi thiết kế

1. **Ranh giới dịch vụ ở đâu?** Client bên ngoài dùng REST; API gateway gọi dịch vụ chấm qua
   gRPC. Tách giao thức bên ngoài khỏi giao thức nội bộ giúp minh họa rõ vai trò của gateway.
2. **Chọn loại RPC nào?** Dùng unary khi cần một kết quả chấm ngay; dùng server streaming để
   gửi nhiều dòng bảng/các tick hoặc thông báo kết quả mới.
3. **Vì sao cần field number ổn định?** Protobuf dùng số field trên wire; đổi số sau khi phát
   hành có thể khiến dữ liệu cũ bị giải mã sai. Khi thêm field mới, giữ số hiện tại và không
   tái sử dụng số đã xóa.
4. **Xử lý lỗi và timeout ra sao?** API đặt deadline 3 giây; `InvalidArgument` trở thành HTTP
   400, `Unavailable`/`DeadlineExceeded` thành HTTP 503 và lỗi RPC khác thành HTTP 502.
5. **Client và server dùng hợp đồng như thế nào?** Cả hai build từ cùng `grading.proto`;
   `GrpcServices="Client"` và `"Server"` sinh stub tương ứng, còn URL dịch vụ được cấu hình
   qua `GradingUrl`.

## Đo kích thước

Client đo chuỗi JSON UTF-8 của cùng một `GradeSubmissionRequest`, rồi so sánh với
`CalculateSize() + 5` byte (payload Protobuf cộng khung gRPC 5 byte). Với request mẫu trong
client, lần chạy kiểm chứng cho kết quả JSON 134 byte và gRPC 79 byte, nhỏ hơn khoảng 41%.
Đây là kích thước body/thông điệp, không gồm HTTP headers; kết quả thay đổi theo dữ liệu.

## Kiểm tra phá thử

| Thao tác | Kết quả mong đợi | Kết quả kiểm chứng |
|---|---|---|
| Chạy REST API khi dịch vụ chấm đang tắt, rồi POST bài | HTTP 503 | Được ánh xạ từ gRPC `Unavailable` |
| Gửi bài với `assignmentId` bằng 0 hoặc `studentId` rỗng | HTTP 400 | Kiểm tra tại REST API trước khi gọi gRPC |
| Bỏ `answerText` khỏi JSON | HTTP 200, bài được chấm với câu trả lời rỗng | API thay null bằng chuỗi rỗng |
| Gọi `GetSubmissionHistory` với `student_id` rỗng qua gRPC | `InvalidArgument`; REST tương ứng trả HTTP 400 | Dịch vụ gRPC xác thực đầu vào |
| Gọi `Divide` với mẫu số 0 | `InvalidArgument` | Client CalcGrpc hiển thị mã trạng thái |
| Gọi `Countdown` với deadline ngắn | `DeadlineExceeded` | Client CalcGrpc nhận lỗi sau các tick đã gửi |
| Đổi field number trong `.proto` ở một phía | Có thể giải mã sai dữ liệu | Phải giữ hợp đồng và đồng bộ build cả client lẫn server |

## Chạy build

Từ thư mục `Bai5` đã chuyển vào ở trên:

```powershell
dotnet build .\CalcGrpc\CalcGrpc.slnx
dotnet build .\GrpcSubmissionSystem\GrpcSubmissionSystem.slnx
```

Các request REST thành công và lỗi được liệt kê trong
`GrpcSubmissionSystem/requests.http` từ thư mục `Bai5`.

## Ảnh minh chứng chạy

Ảnh được tạo từ stdout của client và response thật của REST API trong lần chạy kiểm chứng.
Lần chụp dùng các cổng tạm 5221/5222/5223 vì cổng 5200 đang được sử dụng; cấu hình mặc định
của bài không thay đổi.

![CalcGrpc: phép tính, lỗi RPC và server streaming](../screenshots/calcgrpc-run.png)

![EduSubmit: gọi gRPC trực tiếp và REST nộp bài/lấy lịch sử](../screenshots/edusubmit-run.png)

### Ảnh chụp màn hình minh chứng

Các ảnh dưới đây là ảnh chụp màn hình do người học cung cấp, thể hiện client CalcGrpc,
gọi RPC và REST API, các trường hợp lỗi, cùng log phía máy chủ:

![CalcGrpc client: phép tính, xử lý lỗi và streaming](../screenshots/bai5-calcgrpc-client.png)

![EduSubmit: gRPC client và lịch sử bài nộp](../screenshots/bai5-edusubmit-grpc-client-history.png)

![EduSubmit: kiểm tra REST API và lỗi request](../screenshots/bai5-edusubmit-rest-error.png)

![EduSubmit: kết quả chấm bài và client gRPC](../screenshots/bai5-edusubmit-grading.png)

![CalcGrpc: log lỗi RPC và hủy server streaming](../screenshots/bai5-calcgrpc-server-logs.png)
