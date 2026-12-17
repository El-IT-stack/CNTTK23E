# Bài 5 – Giao tiếp giữa các dịch vụ với gRPC

**Đàm Văn Việt – dtc245200682**  
Email: dtc245200682@ictu.edu.vn · GitHub: Viet0810  
Môn: Phát triển ứng dụng phân tán · Giảng viên: TS. Dương Thu Mây  
Ngày thực hành và kiểm chứng: **09/12/2026**

Bài nộp: **[PR #236](https://github.com/PTUDPTK23/CNTTK23E/pull/236)**, nhánh `bai5-dtc245200682`.

Bài này gồm CalcGrpc và EduSubmit. Với CalcGrpc, em gọi các phép tính từ console để làm quen với hợp đồng `.proto`, lỗi và server streaming. Sang EduSubmit, bên gọi gRPC là một Web API: sinh viên gửi JSON vào API nộp bài, API gọi dịch vụ chấm rồi trả điểm về JSON. Điểm hiện được mô phỏng bằng độ dài câu trả lời, chưa phải chấm nội dung bài.

Nội dung bám theo `Bai5_gRPC_Bai-giang.pdf`: CalcGrpc trang 30–46, EduSubmit trang 48–62, tiêu chí nộp bài trang 63. Đã làm Sqrt bắt buộc, Countdown, BT1 lịch sử, BT2 streaming, BT3 đo 100 lần và BT4 thiết kế hợp đồng thông báo.

## 1. Cấu trúc và điều kiện chạy

```text
Bai5/
├── README.md
├── DU-DOAN.md
├── CalcGrpc/
│   ├── CalcGrpc.slnx
│   └── src/
│       ├── CalcGrpcService/       # cổng 5200, HTTP/2
│       └── CalcGrpcClient/
├── GrpcSubmissionSystem/
│   ├── GrpcSubmissionSystem.slnx
│   ├── requests.http
│   ├── exercises/notification.proto
│   └── src/
│       ├── Grading.GrpcService/   # gRPC 5101, REST benchmark 5102
│       ├── Submission.GrpcApi/    # REST 5000
│       └── Submission.GrpcClient/
├── verify.py
└── evidence/                     # log build, client, server và kết quả HTTP
```

Máy cần .NET SDK 10, có Internet khi restore NuGet lần đầu. Lần kiểm chứng này dùng SDK **10.0.403**, Python **3.13** và Windows. Python chỉ cần khi chạy `verify.py`; chạy các chương trình .NET riêng không cần Python.

Các gói: máy chủ dùng `Grpc.AspNetCore 2.85.0`; phía gọi dùng `Google.Protobuf 3.36.2`, `Grpc.Net.Client 2.85.0`, `Grpc.Tools 2.86.0`. `Grpc.Tools` có `PrivateAssets="all"`. Cả API và console EduSubmit tham chiếu cùng `grading.proto` trong project dịch vụ chấm, không chép riêng hai bản hợp đồng.

Trước khi build, dừng chương trình cũ bằng Ctrl+C. Nếu báo tệp `.exe` đang được sử dụng hoặc cổng đã có người nghe, kiểm tra terminal cũ trước; không cần xóa `bin` hay `obj` để sửa lỗi này.

## 2. Build và chạy

Mở PowerShell tại thư mục `Bai5` của bài nộp. Bản làm việc trên máy em là `D:\ptudpt\bai5`.

```powershell
dotnet build CalcGrpc/CalcGrpc.slnx
dotnet build GrpcSubmissionSystem/GrpcSubmissionSystem.slnx
```

### CalcGrpc

Terminal 1, giữ máy chủ chạy:

```powershell
dotnet run --project CalcGrpc/src/CalcGrpcService --no-launch-profile --urls http://localhost:5200
```

Terminal 2:

```powershell
dotnet run --project CalcGrpc/src/CalcGrpcClient -- http://localhost:5200
```

Client chạy bốn phép tính, Sqrt, bảng cửu chương, Countdown, deadline, hủy và thí nghiệm field number. Kết thúc thành công in `CALC RESULT: 21 checks passed.` và tự thoát. Nếu kết quả sai, client in `FAIL` và trả exit code 1.

### EduSubmit

Mở ba terminal, đều tại `Bai5`. Terminal 1 chạy dịch vụ chấm:

```powershell
dotnet run --project GrpcSubmissionSystem/src/Grading.GrpcService --no-launch-profile
```

Cổng **5101** phục vụ gRPC với HTTP/2; **5102** phục vụ REST cho BT3. Hai endpoint được cấu hình trong `appsettings.json`, vì vậy không cần truyền `--urls` cho project này.

Terminal 2 chạy API:

```powershell
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcApi --no-launch-profile --urls http://localhost:5000
```

Terminal 3 gửi bài từ PowerShell:

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
```

Kết quả cần có `score = 8`, `grader = Grading.GrpcService`. Mã lượt nộp bắt đầu từ 1001 trong mỗi lần chạy API và tăng dần. Terminal dịch vụ chấm có dòng `[Grading] cham bai ... cua SV001: 8 diem`.

Chạy tiếp console để gọi gRPC trực tiếp, kiểm tra lịch sử, streaming và đo dữ liệu:

```powershell
dotnet run --project GrpcSubmissionSystem/src/Submission.GrpcClient -- http://localhost:5101 http://localhost:5000 http://localhost:5102
```

Client tạo mã sinh viên riêng cho từng lượt kiểm thử để không lẫn lịch sử cũ. Luồng Watch nhận hai bài của cùng sinh viên, bỏ qua bài của người khác rồi hủy. Cuối chương trình có `EDU RESULT: 22 checks passed; benchmark 100 REST + 100 gRPC.`

Để gửi từng ca bằng VS Code REST Client, mở [requests.http](GrpcSubmissionSystem/requests.http) rồi bấm **Send Request**. File có 16 ca, trong đó R06 yêu cầu chủ động dừng dịch vụ chấm nhưng giữ API chạy. REST Client dùng cho REST; gRPC thuần được gọi bằng console.

## 3. Hợp đồng và cách xử lý

Luồng nộp bài:

```text
PowerShell / REST Client
  -- HTTP/1.1 + JSON --> Submission.GrpcApi :5000
  -- HTTP/2 + Protobuf --> Grading.GrpcService :5101
  <-- GradeSubmissionReply: điểm, nhận xét, tên dịch vụ
  <-- HTTP 200 + JSON: submissionId, score, feedback, grader
```

API kiểm tra `assignmentId > 0`, `studentId` và `answerText` không rỗng trước khi tạo message Protobuf. Mỗi lần gọi chấm có deadline 3 giây và nhận token hủy từ HTTP request. Lỗi nghiệp vụ gRPC `InvalidArgument` được ánh xạ 400; lỗi dịch vụ hoặc quá hạn được trả 503. Trường hợp bên gọi HTTP đã hủy thì API dùng 499 nếu còn có thể ghi phản hồi.

### Năm câu hỏi thiết kế gRPC

1. **Ranh giới ở đâu?** API nộp bài gọi dịch vụ chấm qua mạng. Máy khách ngoài chỉ cần biết REST ở cổng 5000; địa chỉ dịch vụ chấm là cấu hình nội bộ. API cần có điểm để phản hồi nên lời gọi này chờ kết quả.
2. **Chọn thủ tục nào?** `GradeSubmission` và `GetSubmissionHistory` là unary: một yêu cầu, một phản hồi. `WatchSubmissions` là server streaming: mở một yêu cầu để nhận nhiều kết quả chấm mới.
3. **Truyền dữ liệu gì?** Yêu cầu chấm có mã lượt nộp, mã bài tập, mã sinh viên, câu trả lời. Phản hồi có mã lượt nộp, điểm, nhận xét và tên dịch vụ chấm. Lịch sử thêm thời điểm chấm UTC. Các tên và số trường nằm trong [grading.proto](GrpcSubmissionSystem/src/Grading.GrpcService/Protos/grading.proto).
4. **Lỗi và thời gian xử lý ra sao?** Dữ liệu sai trả `InvalidArgument`; kết nối lỗi thường là `Unavailable`, hết hạn là `DeadlineExceeded`. Deadline không có nghĩa công việc chắc chắn đã được hoàn tác; bản này truyền token xuống `Task.Delay` và kiểm tra token trước khi lưu kết quả.
5. **Quản lý kết nối thế nào?** API đọc `GradingUrl` từ cấu hình, đăng ký `GrpcChannel` và client bằng singleton trong DI để dùng lại kết nối. Không tạo kênh mới cho từng POST. Console cũng dùng lại một kênh trong suốt lượt chạy.

### Chấm điểm và lịch sử

Độ dài được tính sau `Trim()`:

| Độ dài câu trả lời | Điểm |
|---|---:|
| Từ 80 ký tự | 10 |
| Từ 40 đến 79 | 8 |
| Từ 12 đến 39 | 6 |
| Từ 1 đến 11 | 3 |
| Rỗng hoặc toàn khoảng trắng | Từ chối, 400 / InvalidArgument |

`GetSubmissionHistory` giữ đúng package `edusubmit.grading`, service `GradingService`, các số trường theo BT1. `HistoryReply.records` là `repeated GradeRecord`; sinh viên chưa nộp nhận danh sách rỗng, thiếu mã sinh viên nhận `InvalidArgument`. Có thêm REST `GET /api/submissions/history/{studentId}` để đọc lại từ API ngoài.

Kho lịch sử là singleton trong RAM, đọc/ghi có `lock`. Mỗi lần lưu hoặc trả bản ghi đều clone message để tránh sửa chung đối tượng. `WatchSubmissions` đăng ký một Channel riêng cho từng kết nối và lọc đúng mã sinh viên. Server gửi header `watch-ready` sau khi đăng ký; client đợi header này rồi mới nộp bài, không dùng thời gian chờ ước lượng. Khi hủy, server gỡ đăng ký trong `finally`.

Mỗi luồng đệm tối đa 128 bản ghi. Nếu client đọc quá chậm và đầy bộ đệm, luồng kết thúc với `ResourceExhausted`; client có thể đọc lại lịch sử. Luồng chỉ phát bài mới sau khi đăng ký, không tự phát lại bài cũ. Ca đầy bộ đệm chưa nằm trong bộ kiểm thử hiện tại.

## 4. Kết quả đã chạy

Lần kiểm chứng được lưu từ **09:45:06 đến 09:45:40 ngày 09/12/2026, UTC+7**. Hai solution build **0 lỗi, 0 cảnh báo**. Bộ kiểm thử đạt **92 điều kiện**: 21 trong client CalcGrpc, 22 trong client EduSubmit và 49 kiểm tra điều phối/build/HTTP trong Python. Ngoài ra benchmark thực hiện 100 lời gọi cho mỗi giao thức và kiểm tra điểm trả về.

| Nội dung | Kết quả thực tế |
|---|---|
| Add(10,20), Subtract(10,3), Multiply(7,8), Divide(100,4) | 30; 7; 56; 25 |
| Divide(10,0), Sqrt(-4) | InvalidArgument |
| Sqrt(16) | 4 |
| Bảng cửu chương 7 | Đủ 10 dòng, đúng thứ tự và kết quả |
| Bảng 9, mỗi dòng 200 ms, deadline 700 ms | Nhận 4 dòng rồi DeadlineExceeded |
| Countdown(5), deadline 2,5 giây | Nhận 5, 4, 3 rồi DeadlineExceeded |
| Countdown(5), hủy sau 100 ms | Nhận 5 rồi Cancelled |
| Chấm trực tiếp gRPC | Đúng các ngưỡng 11/12, 39/40, 79/80 và Trim |
| REST nộp câu trả lời mẫu / câu “ok” | HTTP 200, điểm 8 / 3, đúng tên dịch vụ chấm |
| BT1 lịch sử | Đúng sinh viên, ID, điểm, mã bài và thời điểm UTC |
| BT2 streaming | Nhận đúng hai bài của sinh viên đang theo dõi, không nhận bài xen kẽ của người khác |
| 12 lượt REST chạy đồng thời | Đều HTTP 200, 12 ID khác nhau và lịch sử giữ đủ 12 bản ghi |
| JSON hỏng / thiếu Content-Type / sai method | 400 / 415 / 405; ca 405 có Allow: POST |
| Dịch vụ chấm trễ 4 giây | API trả 503 DeadlineExceeded khoảng 3 giây; không lưu lượt chấm bị hủy |

Số phần tử nhận trước deadline phụ thuộc lịch chạy và độ trễ; bảng trên ghi đúng lần đã lưu, không buộc mọi máy phải nhận cùng số dòng.

Minh chứng: [log tổng](evidence/verification-results.txt), [kết quả HTTP và số đo](evidence/results.json), [client CalcGrpc](evidence/client-calc.txt), [client EduSubmit](evidence/client-edu.txt), [máy chủ chấm](evidence/server-grading.txt), [build CalcGrpc](evidence/build-calc.txt), [build EduSubmit](evidence/build-edu.txt). Log có lệnh, thời gian và exit code; không thay bằng kết quả dự kiến.

Muốn tự chạy lại toàn bộ, dừng các server trước rồi chạy tại `Bai5`:

```powershell
python verify.py
```

Script tự build, khởi động các dịch vụ, gửi request, chạy client, thử các cấu hình lỗi rồi dừng đúng những tiến trình nó đã tạo. Nếu cổng đang bị chiếm, script dừng để tránh kiểm thử nhầm server cũ. Mỗi lần chạy sẽ cập nhật log trong `evidence/`.

## 5. Phá thử: dự đoán và kết quả

Bảng dự đoán gốc được lưu trước khi chạy tại [DU-DOAN.md](DU-DOAN.md). Có một điểm khác dự đoán: không phải cứ tắt dịch vụ là API luôn thấy `Unavailable`. Trong lần chạy này, deadline 3 giây hết trước khi kênh báo lỗi kết nối nên API nhận `DeadlineExceeded`. Client gọi trực tiếp với hạn 5 giây nhận `Unavailable`. Cả hai trường hợp API đều trả 503 như yêu cầu.

| Thao tác | Dự đoán trước | Kết quả thật | Giải thích |
|---|---|---|---|
| Tắt dịch vụ chấm, giữ API chạy | 503, Unavailable | 503, DeadlineExceeded; client trực tiếp nhận Unavailable | Phụ thuộc thời điểm phát hiện lỗi kết nối và deadline của từng lời gọi |
| Đổi GradingUrl sang cổng 5999 | 503 | 503, DeadlineExceeded | Không có dịch vụ nhận; deadline giới hạn thời gian chờ |
| Thiếu answerText hoặc truyền null | 400 | 400 INVALID_SUBMISSION | Kiểm tra trước khi gán chuỗi vào message; đã sửa lỗi 500 của mã mẫu |
| JSON hỏng / không có Content-Type / GET vào POST | 400 / 415 / 405 | Đúng cả ba | Tầng REST từ chối trước khi gọi gRPC |
| Gửi HTTP/1.1 vào 5101 | 400 HTTP/2 only | Đúng 400 và thông báo HTTP/2 only | Dịch vụ chỉ nhận HTTP/2 ở endpoint gRPC |
| Ép endpoint chấm sang Http1 | 503, Internal | 503, Internal, HTTP_1_1_REQUIRED | Kênh gRPC không dùng được HTTP/1.1 |
| Thêm trễ chấm 4 giây | 503 DeadlineExceeded | Đúng; lịch sử vẫn rỗng | API chỉ đợi 3 giây, server nhận token hủy |
| CalcGrpc Number=10 hoặc DelayMs=-1 | InvalidArgument | Đúng cả hai | Kiểm tra dữ liệu trên máy chủ |
| Client riêng đổi a=2, b=1 | Trừ ra -7, chia ra 0.04 | Đúng cả hai | Máy chủ giải mã theo số trường nên hai giá trị bị đảo |
| Client riêng đổi tên a, giữ số 1 | Trừ vẫn ra 7 | Đúng 7 | Đổi tên không đổi mã nhận diện nhị phân |

Thí nghiệm field number dùng hai message riêng trong `wire-experiments.proto`, gửi vào chính phương thức server đang chạy. Hợp đồng chính được giữ đúng để các lần chạy tiếp theo không bị ảnh hưởng.

Lượt chạy đầu dừng do bộ kiểm thử bắt buộc sai rằng lỗi tắt dịch vụ phải luôn là `Unavailable`. Kết quả đó vẫn lưu ở [initial-run.json](evidence/initial-run.json). Sau khi đối chiếu phản hồi thực tế, bộ kiểm thử kiểm tra đúng điều kiện 503 kèm lỗi kết nối hoặc deadline; không đổi kết quả dịch vụ để khớp dự đoán.

## 6. JSON và Protobuf: số đo của bài

Console đo cùng một yêu cầu chấm và phản hồi. JSON tính số byte UTF-8 thực tế; Protobuf tính bằng `CalculateSize()`. Cột cuối cộng thêm 5 byte khung gRPC cho mỗi message, chưa tính header HTTP/2.

| Dữ liệu | JSON | Protobuf thuần | Protobuf + khung gRPC |
|---|---:|---:|---:|
| Yêu cầu | 134 B | 74 B | 79 B |
| Phản hồi | 127 B | 79 B | 84 B |
| Tổng | 261 B | 153 B | 163 B |

Trong yêu cầu này Protobuf thuần nhỏ hơn vì không truyền tên trường. Tuy nhiên, chỉ nhìn số byte nội dung chưa đủ để kết luận tốc độ.

### BT3: 100 lần gọi cùng chức năng

REST benchmark ở **5102** gọi cùng hàm tính điểm với gRPC **5101**. Không đo REST API 5000 vì đường đó đi thêm một chặng gRPC. Cả hai đường dùng mã sinh viên `BENCH`, không lưu lịch sử và không ghi log từng lần. Mỗi đường warm-up một lần, dùng lại kết nối rồi gọi tuần tự 100 lần.

Byte được đếm bằng `SocketsHttpHandler.ConnectCallback` bọc `NetworkStream`. Đây là byte ứng dụng đi qua socket, gồm HTTP header và khung; không gồm header TCP/IP, truyền lại TCP hay TLS. Không bật TLS trong bài thực hành.

| Giao thức | Gửi | Nhận | Tổng | Thời gian 100 lần |
|---|---:|---:|---:|---:|
| REST/JSON | 27.200 B | 28.600 B | 55.800 B | 26,7615 ms |
| gRPC/Protobuf | 34.090 B | 11.651 B | 45.741 B | 47,2745 ms |

Tổng byte gRPC bằng khoảng **81,97%** REST trong lần đo này. Phần gửi gRPC còn lớn hơn REST do header, deadline và khung; phần phản hồi nhỏ hơn nên tổng vẫn giảm. Thời gian gRPC lại cao hơn trên máy này. Với request nhỏ, chạy tuần tự trên localhost và thứ tự đo REST trước, kết quả không chứng minh gRPC luôn nhanh hơn. Header HTTP/2, lập lịch và trạng thái kết nối có thể làm số đo thay đổi ở lần chạy khác.

## 7. Giải thích và câu hỏi ôn tập

**Client stub, server stub làm gì?** Client stub đóng gói yêu cầu thành Protobuf và gửi qua HTTP/2. Server stub giải mã, gọi phương thức hiện thực rồi đóng gói phản hồi. Luồng là `console/API → client stub → mạng → server stub → hàm xử lý → phản hồi`. Cú pháp gọi giống hàm nhưng vẫn có lỗi mạng, thời hạn và hủy.

**Ba điểm chính của gRPC so với cách RPC cổ điển?** gRPC dùng HTTP/2 cho truyền tải, Protobuf làm hợp đồng/định dạng và công cụ sinh stub nhiều ngôn ngữ; hỗ trợ bốn kiểu gọi unary, server streaming, client streaming và bidirectional streaming. Bài này dùng hai kiểu đầu.

**Vì sao Server và Client khác nhau?** `GrpcServices="Server"` sinh lớp cơ sở để máy chủ kế thừa và override. `GrpcServices="Client"` sinh client để gọi dịch vụ. `Submission.GrpcApi` nhận HTTP từ ngoài nhưng gọi gRPC vào trong, nên phần Protobuf của nó phải là **Client**. Không sửa mã sinh trong `obj/` và không đưa `bin/obj` lên Git.

**Vì sao không đổi field number?** Trên dây, số trường là mã nhận diện. Thí nghiệm đổi số cho thấy chương trình vẫn gọi được nhưng phép trừ đổi từ 7 thành -7. Khi bỏ trường nên đánh dấu `reserved` cả số và tên, thêm trường bằng số mới. Nếu đổi kiểu không tương thích hoặc thay đổi lớn, tách package phiên bản mới; không giả định mọi thay đổi đều tương thích với client cũ.

**JSON và Protobuf khác gì ngoài số byte?** JSON đọc trực tiếp bằng mắt và tiện với công cụ HTTP. Protobuf có mã sinh và kiểu rõ khi build, nhưng khó đọc gói tin bằng mắt. Cả hai vẫn cần kiểm tra nghiệp vụ khi chạy; có kiểu `int32` không có nghĩa mã bài tập âm là hợp lệ. Tốc độ phải đo trong điều kiện cụ thể như bảng BT3.

**API ngoài và trong khác nhau thế nào?** Bên ngoài nhận JSON qua REST 5000. API chuyển DTO sang `GradeSubmissionRequest`, chờ gRPC 5101 rồi chuyển `GradeSubmissionReply` sang JSON. Dịch vụ chấm không cần biết chi tiết trình bày của máy khách ngoài.

**Dùng gRPC thẳng từ trình duyệt được không?** Trình duyệt không gọi gRPC thuần giống console .NET. Có thể dùng gRPC-Web với cấu hình máy chủ/proxy và client phù hợp; công cụ xem, cache và gỡ lỗi cũng khác REST/JSON. Bài này giữ REST ở biên để thử bằng PowerShell và REST Client.

**Khi nào chọn hàng đợi?** Cách chờ gRPC phù hợp với bài chấm nhanh và cần điểm ngay. Nếu chấm mất vài phút hoặc phải giữ việc khi worker tắt, nên nhận bài rồi đưa vào hàng đợi, trả mã theo dõi và xử lý nền. Bản hiện tại trả 503 khi không chấm được, chưa có cơ chế lưu việc chờ.

**Luyện tập C trang 45:** gọi RPC đã khai báo nhưng chưa override → `Unimplemented`; hủy Countdown sau 100 ms → `Cancelled`; server ném Exception thường → thường là `Unknown` với chi tiết chung; server tắt → `Unavailable` khi kết nối bị báo lỗi. Hai ca giữa liên quan tới khác biệt lỗi nghiệp vụ và lỗi không được xử lý; bản chấm này dùng `RpcException` cho dữ liệu sai. Ca chưa override và Exception thường được trả lời theo lý thuyết, không ghi là thí nghiệm đã chạy.

**BT4 chọn kiểu gọi nào?** [notification.proto](GrpcSubmissionSystem/exercises/notification.proto) có `SendNotification` unary để xác nhận đã nhận và trả ID, `WatchNotifications` server streaming để nhận nhiều thông báo theo thời gian. Enum bắt đầu bằng `UNSPECIFIED = 0` theo proto3. File đã được đưa vào build để kiểm tra cú pháp; BT4 chỉ thiết kế hợp đồng, không triển khai dịch vụ thông báo.

## 8. Nhật ký thực hành

| Chặng | Việc thực hiện và kiểm chứng |
|---|---|
| CalcGrpc ban đầu | Đã có bốn phép tính, lỗi, deadline và bảng cửu chương; ghi nhận mã ban đầu vào Git |
| Trước các thí nghiệm mới | Ghi bảng dự đoán riêng, giữ nguyên dự đoán khi kết quả khác |
| E1–E2 | Tạo solution ba project, cài gói, viết grading.proto và sinh mã hai phía; build sạch |
| E3–E5 | Viết dịch vụ chấm, cấu hình HTTP/2, đăng ký client DI và POST REST có deadline/validation |
| E6 | Thêm kho lịch sử, BT1, Channel và BT2 theo mã sinh viên |
| C1–C2 | Bổ sung Sqrt, Countdown, client tự đối chiếu và thử thay số/tên trường |
| E7–E8 | Client trực tiếp, số đo nội dung/socket, 16 ca requests.http và notification.proto |
| E9 | Chạy toàn bộ kịch bản; sửa kỳ vọng lỗi kết nối quá chặt; lưu lần chạy đạt 92 kiểm tra |
| Hồ sơ | Viết báo cáo từ log đã chạy và chuẩn bị nhánh nộp đúng thư mục sinh viên |

Các chặng có commit thực tế trong quá trình làm. Không đổi ngày commit để mô phỏng lịch sử trước đó. Chi tiết nộp bài và commit của nhánh lớp được ghi tại [GIT-STATUS.md](GIT-STATUS.md).

## 9. Đối chiếu tiêu chí trang 63

| Tiêu chí | Điểm tối đa | Minh chứng |
|---|---:|---|
| Chạy được | 4 | Hai solution build sạch; CalcGrpc bốn phép + Sqrt + streaming; REST 5000 trả điểm từ gRPC; console gọi 5101 trực tiếp; BT1 và các phần mở rộng đã có |
| requests.http | 2 | 16 ca, đủ sáu ca bắt buộc; thành công, câu ngắn, thiếu answerText, JSON hỏng và hướng dẫn tắt dịch vụ lấy 503 |
| Giải thích | 2 | Năm câu thiết kế, Server/Client, luồng ngoài/trong, bảng đo thật và giải thích giới hạn phép đo |
| Phá thử | 1 | Dự đoán lưu trước; bảng mười dòng kèm kết quả thực tế, cả trường hợp khác dự đoán |
| Git & PR | 1 | Hơn tám commit theo chặng; .gitignore loại bin/obj; nhánh riêng, diff chỉ thuộc thư mục cá nhân; đã mở PR #236. Trạng thái thực tế xem GIT-STATUS |

Đây là đối chiếu bài làm với yêu cầu, không phải điểm do giảng viên chấm. PDF không ghi hạn Bài 5 cụ thể; README repo lớp được kiểm tra trong buổi làm chưa có thông báo hạn riêng cho bài này.

PDF có nhắc `KiemThu/KichBanTest.cs`, nhưng tệp đó không có trong bộ tài liệu hiện tại hoặc bản main repo lớp đã tải. Vì vậy chưa chạy bộ kiểm thử riêng của giảng viên; `verify.py` là công cụ tự kiểm của bài làm.

## 10. Giới hạn hiện tại

Lịch sử nằm trong RAM, mất khi dịch vụ chấm khởi động lại. Mã lượt nộp của API tăng trong một tiến trình và bắt đầu lại khi API khởi động; chưa phải bộ sinh ID dùng chung cho nhiều máy. Dịch vụ chưa có cơ sở dữ liệu, xác thực hay bộ chấm thật. Nếu dùng thực tế cần lưu dữ liệu bền vững, quản lý ID và quyền truy cập trước khi mở ra ngoài.

Điều em rút ra rõ nhất là cùng trả được HTTP 200 chưa đủ để kết luận hệ thống chạy đúng. Phải nhìn được log dịch vụ chấm, đối chiếu dữ liệu lịch sử và thử khi dịch vụ bên trong hỏng. Tương tự, Protobuf nhỏ hơn trong phép đo nội dung nhưng không tự đảm bảo lời gọi nhanh hơn REST trên localhost.

## 11. Ảnh minh chứng chạy trực tiếp

Ảnh chụp trên máy ngày 09/12/2026 nằm trong thư mục [anh/](anh/). Các ảnh đầu ghi lại CalcGrpc ở chặng ban đầu; ảnh 12–17 bổ sung các luồng của bản hoàn thiện. Log kiểm thử tự động ở mục 4 vẫn giữ nguyên kết quả của lượt chạy trước.

| Ảnh | Nội dung |
|---|---|
| [01](anh/01-client-phep-tinh-va-xu-ly-loi.png) | CalcGrpc: bốn phép tính, chia cho 0, deadline và hủy |
| [02](anh/02-client-streaming-va-deadline.png) | Bảng cửu chương đủ 10 dòng; deadline ngắt luồng |
| [03](anh/03-build-va-chay-server-client.png) | Build thành công, máy chủ cổng 5200 và kết quả client |
| [04](anh/04-server-loi-chia-cho-0.png) | Máy chủ báo InvalidArgument khi chia cho 0 |
| [05](anh/05-server-log-streaming.png) | Log máy chủ gửi từng dòng streaming |
| [06](anh/06-edusubmit-nop-bai-va-cham-diem.png) | EduSubmit: REST trả 8 điểm, đúng tên dịch vụ và log chấm bài |
| [07](anh/07-edusubmit-client-22-checks-va-benchmark.png) | Client EduSubmit đạt 22 kiểm tra và benchmark 100 lượt mỗi giao thức |
| [08](anh/08-edusubmit-lich-su-bt1.png) | BT1: đọc lịch sử SV001 qua REST |
| [09](anh/09-rest-thanh-cong-r01-r03.png) | R01–R03: HTTP 200, câu trả lời mẫu 8 điểm, câu ngắn 3 điểm |
| [10](anh/10-rest-loi-400-r04-r05.png) | R04–R05: thiếu answerText và JSON hỏng đều trả 400 |
| [11](anh/11-rest-503-tat-dich-vu-cham.png) | R06: tắt dịch vụ chấm, API còn chạy và trả 503 DeadlineExceeded |
| [12](anh/12-edusubmit-grpc-truc-tiep-va-bt1.png) | Gọi gRPC trực tiếp, ngưỡng điểm, dữ liệu sai và lịch sử BT1 |
| [13](anh/13-edusubmit-streaming-bt2.png) | BT2 chỉ nhận hai bài đúng sinh viên; lịch sử khớp thông báo |
| [14](anh/14-edusubmit-tong-ket-22-checks.png) | Lượt chạy lại EduSubmit: 22 kiểm tra đạt và số đo REST/gRPC |
| [15](anh/15-calc-countdown-va-huy.png) | Countdown nhận 5, 4, 3 rồi hết hạn; hủy trả Cancelled |
| [16](anh/16-calc-sqrt-va-loi.png) | Sqrt(16) = 4, Sqrt(-4) trả InvalidArgument |
| [17](anh/17-calc-tong-ket-21-checks.png) | CalcGrpc đạt 21 kiểm tra, gồm thí nghiệm số trường Protobuf |

Hai log của lần thao tác trực tiếp: [REST và lịch sử](evidence/manual-http-rest-20261209-110551.txt), [tắt dịch vụ chấm](evidence/manual-http-503-20261209-110721.txt). Đã đối chiếu nội dung phản hồi: điểm 8/3, lịch sử đúng SV001, HTTP 400 và 503. Các dòng PASS trong script dưới chỉ kiểm tra mã HTTP.

Để lấy lại minh chứng HTTP bằng PowerShell, giữ dịch vụ chấm và API chạy rồi thực hiện tại thư mục Bai5:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\capture-http-evidence.ps1
```

Sau đó dừng riêng dịch vụ chấm bằng Ctrl+C, giữ API chạy và thử ca lỗi:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\capture-http-evidence.ps1 -GradingDown
```

Script lưu log có thời gian trong evidence/. Bật lại dịch vụ chấm sau ca 503. requests.http vẫn là bộ ca REST dùng để nộp và thử từng yêu cầu.
