# Bài 5 – Giao tiếp giữa các dịch vụ với gRPC

- Sinh viên: Nguyễn Công Vĩnh – dtc251200016
- Gồm 2 dự án: **CalcGrpc** (luyện kỹ thuật gRPC) và **GrpcSubmissionSystem** (EduSubmit: API nộp bài REST gọi dịch vụ chấm bằng gRPC).
- .NET 10, gói `Grpc.AspNetCore 2.85.0`, `Google.Protobuf 3.36.2`, `Grpc.Net.Client 2.85.0`, `Grpc.Tools 2.86.0`.

## Cấu trúc thư mục

```
Bai5/
├─ README.md
├─ CalcGrpc/
│  ├─ CalcGrpc.slnx
│  └─ src/
│     ├─ CalcGrpcService/      máy chủ gRPC, cổng 5200 (Protos/calculator.proto, Services/CalculatorService.cs)
│     └─ CalcGrpcClient/       máy khách console
└─ GrpcSubmissionSystem/
   ├─ GrpcSubmissionSystem.slnx
   ├─ requests.http            các ca REST ở cổng 5000
   └─ src/
      ├─ Grading.GrpcService/  dịch vụ chấm gRPC, cổng 5101 (Protos/grading.proto, Services/GradingService.cs, GradeStore.cs)
      ├─ Submission.GrpcApi/   API nộp bài REST, cổng 5000, gọi gRPC vào trong
      └─ Submission.GrpcClient/ máy khách console gọi gRPC trực tiếp, đo JSON/Protobuf, gọi BT1
```

## Cách chạy

### CalcGrpc (2 terminal, trong thư mục `Bai5/CalcGrpc`)

```
dotnet run --project src/CalcGrpcService --urls http://localhost:5200
dotnet run --project src/CalcGrpcClient
```

### GrpcSubmissionSystem (3 terminal, trong thư mục `Bai5/GrpcSubmissionSystem`)

Bật dịch vụ chấm **trước**, rồi API, rồi mới gửi bài:

```
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000
dotnet run --project src/Submission.GrpcClient
```

Gửi bài qua REST (PowerShell):

```
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
```

Dịch vụ chấm chỉ nói HTTP/2 (`"Kestrel": { "EndpointDefaults": { "Protocols": "Http2" } }` trong `appsettings.json`), nên không mở bằng trình duyệt hay REST Client được. API ở cổng 5000 nói HTTP/1.1 bình thường.

## Kết quả chạy

### CalcGrpc – máy khách

```
Da ket noi den CalcGrpcService tai http://localhost:5200.
Add(10, 20) = 30
Subtract(10, 3) = 7
Multiply(7, 8) = 56
Divide(100, 4) = 25
Divide(10, 0) -> Loi RPC: InvalidArgument - Khong the chia cho 0.
Add voi deadline qua khu -> Loi RPC: DeadlineExceeded
Add bi huy -> Loi RPC: Cancelled
Server streaming: bang cuu chuong 7
nhan dong 1: 7 x 1 = 7
nhan dong 2: 7 x 2 = 14
nhan dong 3: 7 x 3 = 21
nhan dong 4: 7 x 4 = 28
nhan dong 5: 7 x 5 = 35
nhan dong 6: 7 x 6 = 42
nhan dong 7: 7 x 7 = 49
nhan dong 8: 7 x 8 = 56
nhan dong 9: 7 x 9 = 63
nhan dong 10: 7 x 10 = 70
Luong co deadline 700 ms, moi dong 200 ms
nhan dong 1: 9 x 1 = 9
nhan dong 2: 9 x 2 = 18
nhan dong 3: 9 x 3 = 27
nhan dong 4: 9 x 4 = 36
-> Loi RPC: DeadlineExceeded sau 4 dong
```

### CalcGrpc – máy chủ

```
[Server] da gui dong 1
...
[Server] da gui dong 10
[Server] da gui dong 1
[Server] da gui dong 2
[Server] da gui dong 3
[Server] da gui dong 4
info: Grpc.AspNetCore.Server.ServerCallHandler[28]
      Service method 'MultiplicationTable' canceled.
```

- Lỗi chia cho 0 của máy chủ đến máy khách nguyên vẹn (mã `InvalidArgument` + thông điệp).
- Luồng bảng 9 bị cắt sau 4 dòng vì deadline 700 ms; 4 dòng đã nhận vẫn dùng được. Deadline lan sang máy chủ: `Task.Delay(…, context.CancellationToken)` dừng ngay nên máy chủ không gửi tiếp dòng 5–10.

### GrpcSubmissionSystem – nộp bài qua REST (cổng 5000), API gọi gRPC chấm

```
submissionId score feedback                                            grader
------------ ----- --------                                            ------
        1001     8 Bai nop co cau tra loi ro rang, du thong tin chinh. Grading.GrpcService
```

Cửa sổ dịch vụ chấm (5101):

```
[Grading] cham bai 1001 cua SV001: 8 diem
```

`grader = Grading.GrpcService` và dòng `[Grading]` chứng tỏ lời gọi nội bộ qua gRPC đã diễn ra.

### GrpcSubmissionSystem – máy khách gọi gRPC trực tiếp, đo byte, BT1

```
(1) Goi gRPC truc tiep toi http://localhost:5101
    Bai 1001: 8 diem - Bai nop co cau tra loi ro rang, du thong tin chinh. (cham boi Grading.GrpcService)
(2) So kich thuoc noi dung goi tin
    Yeu cau  : JSON 134 | Protobuf 79
    Phan hoi : JSON 127 | Protobuf 84
    Tong     : JSON 261 | Protobuf 163
    Protobuf (hex): 08E90710011A055356303031223C67...
(3) BT1 - Lich su cham cua SV001: 1 bai
    Bai 1001 (bai tap 1): 8 diem luc 2026-12-09 11:12:32
(4) BT1 - student_id rong -> Loi RPC: InvalidArgument - Thieu student_id.
```

## Các ca trong requests.http (cổng 5000)

| Ca | Yêu cầu | Kết quả |
|---|---|---|
| 1 | `GET /` | 200, `Submission.GrpcApi dang chay. POST /api/submissions -> gRPC http://localhost:5101` |
| 2 | Nộp bài, câu trả lời 60 ký tự | 200, `score: 8` |
| 3 | Nộp bài, câu trả lời `"ok"` | 200, `score: 3`, nhận xét "can bo sung…" |
| 4 | Nộp bài, câu trả lời 97 ký tự | 200, `score: 10` |
| 5 | Thiếu `answerText` | 400 `{"message":"Thieu studentId hoac answerText."}` (trước khi sửa: 500) |
| 6 | JSON hỏng | 400 Bad Request |
| 7 | Thiếu `Content-Type` | 415 Unsupported Media Type |
| 8 | `GET /api/submissions` | 405 Method Not Allowed |
| 9 | (Ghi chú) Tắt dịch vụ chấm rồi gửi lại ca 2 | 503 "Dich vu cham bai khong phan hoi" |

## Phá thử

| # | Thao tác | Dự đoán của em | Kết quả thật | Giải thích |
|---|---|---|---|---|
| 1 | Gửi bài qua API khi dịch vụ chấm (5101) đang tắt | Em tưởng vẫn nhận được điểm như bình thường | 503, lần đầu `gRPC DeadlineExceeded`, các lần sau `gRPC Unavailable: Error connecting to subchannel.` | API bắt `RpcException` nên trả 503 rõ ràng, không sập. Lần đầu kênh còn đang thử kết nối và vượt deadline 3 s; sau đó kênh (singleton) chờ một lúc trước khi thử lại (backoff) nên từ chối ngay bằng `Unavailable`, kể cả khi dịch vụ chấm vừa bật lại. Khởi động lại API (kênh mới) thì hết |
| 2 | Bật lại cả hai dịch vụ rồi gửi bài ngay lần đầu | Em tưởng ra 200 | 503 `gRPC DeadlineExceeded`; gửi lại lần 2 thì 200, `score 8` | Lần gọi đầu tiên sau khi khởi động phải nạp và biên dịch mã gRPC, mở kết nối HTTP/2 ở cả hai phía, chậm hơn deadline 3 s. Deadline quá ngắn cũng có thể gây 503 |
| 3 | Gửi JSON thiếu `answerText` (ca 5) | Em chưa đoán trước khi chạy | Trước khi sửa: 500 `ArgumentNullException: Value cannot be null` tại `GradeSubmissionRequest.set_AnswerText`. Sau khi sửa: 400 | Thiếu trường thì record có `null`; gán `null` vào trường chuỗi của message Protobuf bị `CheckNotNull` từ chối. Lỗi này không phải `RpcException` nên khối `catch` không bắt, lọt ra 500. Đây là lỗi của code giáo trình; đã sửa bằng cách kiểm tra dữ liệu ở đầu `MapPost` và trả 400 |
| 4 | Chạy `Submission.GrpcClient` khi dịch vụ chấm đang tắt | Em tưởng chạy bình thường | `Unhandled exception. Grpc.Core.RpcException: Status(StatusCode="Unavailable", … No connection could be made because the target machine actively refused it.)`, chương trình dừng | Máy khách console không có `try/catch` nên sập; khác với API biên ngoài đã bắt lỗi và trả 503. Gọi qua mạng luôn có thể hỏng nên lời gọi gRPC nên có xử lý lỗi và deadline |

## Thiết kế: 5 câu hỏi (EduSubmit gRPC)

| # | Câu hỏi | Trả lời |
|---|---|---|
| 1 | Ranh giới | Sinh viên chỉ gọi `Submission.GrpcApi` (REST, bên ngoài). `Submission.GrpcApi` gọi `Grading.GrpcService` (gRPC, bên trong). API cần có điểm để trả ngay cho sinh viên nên dùng RPC đồng bộ (chờ kết quả) |
| 2 | Thủ tục | `GradeSubmission` (unary) để chấm một bài; BT1 `GetSubmissionHistory` (unary) để lấy lịch sử chấm của một sinh viên |
| 3 | Thông điệp | Vào: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `answer_text = 4`. Ra: `submission_id = 1`, `score = 2`, `feedback = 3`, `grader = 4`. BT1: `HistoryRequest { student_id = 1 }`, `HistoryReply { student_id = 1, repeated GradeRecord records = 2 }`, `GradeRecord` 6 trường đúng số thứ tự của đề |
| 4 | Lỗi và thời gian | Deadline 3 s cho lời gọi nội bộ; dịch vụ chấm tắt hoặc quá hạn thì API trả 503 thay vì 500; dữ liệu thiếu thì API trả 400; `student_id` rỗng ở BT1 thì dịch vụ chấm trả `InvalidArgument` |
| 5 | Kết nối | `GrpcChannel` tới `http://localhost:5101`, đọc từ `appsettings.json` (`GradingUrl`), đăng ký singleton trong DI. File `grading.proto` đặt trong `Grading.GrpcService`; API và console trỏ tới cùng file đó với `GrpcServices="Client"` |

## Vì sao `GrpcServices="Server"` và `"Client"`

- Chỉ có **một** file hợp đồng (`grading.proto`, `calculator.proto`), đặt ở phía máy chủ. Phía gọi trỏ tới đúng file đó bằng đường dẫn `..\…`, nên sửa hợp đồng một chỗ thì cả hai phía build lại theo.
- `GrpcServices="Server"` sinh lớp cơ sở `GradingService.GradingServiceBase` để **kế thừa** và viết phần chấm (`override`).
- `GrpcServices="Client"` sinh `GradingService.GradingServiceClient` (client stub) để **gọi**: stub lo đóng gói Protobuf, gửi qua HTTP/2 và mở gói kết quả.
- Mỗi phía chỉ có lớp mình cần: máy khách không có `GradingServiceBase`, máy chủ không có `GradingServiceClient`. Lệch tên `rpc` giữa hợp đồng và lớp dịch vụ thì lỗi ngay lúc build.

## Đo JSON và Protobuf

| Nội dung | JSON (REST) | Protobuf (gRPC) | Tỉ lệ |
|---|---|---|---|
| Yêu cầu chấm 1 bài | 134 byte | 79 byte | 59% |
| Phản hồi | 127 byte | 84 byte | 66% |
| Tổng | 261 byte | 163 byte | 62% |

- Protobuf nhỏ hơn vì **không gửi tên trường**, chỉ gửi số thứ tự và giá trị: `08 E9 07` là "trường 1 = 1001". JSON phải gửi lại cả chuỗi `"submissionId"`, `"answerText"`… mỗi lần. 79 byte = 74 byte nội dung + 5 byte khung gRPC.
- Câu trả lời 60 ký tự chiếm phần lớn gói tin nên khoảng cách chỉ khoảng 40%. Trường văn bản càng ngắn thì Protobuf càng có lợi.
- Gọn hơn **không tự động nhanh hơn**: trên cùng một máy với gói nhỏ, thời gian gần như nhau. Lợi thế tốc độ của gRPC rõ hơn khi đi qua mạng thật, gọi nhiều lần song song, thông điệp lớn hoặc dùng streaming.

## API hướng máy khách và API nội bộ

- `Submission.GrpcApi` là **cửa trước**: nhận JSON qua HTTP/1.1, ai cũng thử được bằng trình duyệt, REST Client, PowerShell. Nó đóng vai trò cổng: đổi JSON thành Protobuf rồi gọi vào trong.
- `Grading.GrpcService` là **cửa sau**: chỉ nói HTTP/2 + Protobuf, trình duyệt không gọi được, và không nên lộ ra ngoài. Ưu tiên ở đây là nhanh, gọn, hợp đồng chặt.
- Trong cùng một hệ thống dùng cả hai: REST (hoặc GraphQL) ở biên ngoài cho người dùng, gRPC bên trong giữa các dịch vụ.

## BT1 – GetSubmissionHistory

- Thêm vào `grading.proto` đúng tên và số thứ tự của đề: `rpc GetSubmissionHistory (HistoryRequest) returns (HistoryReply)`, `repeated GradeRecord records = 2`.
- `GradeStore` (đăng ký singleton) ghi lại mỗi lần chấm, có `lock` để an toàn khi nhiều lời gọi đến cùng lúc. Phải tách kho ra ngoài vì gRPC tạo đối tượng dịch vụ mới cho mỗi lời gọi.
- `GetSubmissionHistory` lọc theo `student_id`; `student_id` rỗng thì trả `InvalidArgument`.
- API nộp bài tăng mã bài 1001, 1002, … (`Interlocked.Increment`) thay vì luôn là 1001.
