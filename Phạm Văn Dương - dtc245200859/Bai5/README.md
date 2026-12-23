# Bai 5 - gRPC

Bai lam theo luong thuc hanh trong Bai5_gRPC_Bai-giang.pdf, gom hai phan doc lap:

- `CalcGrpc`: viet `calculator.proto` truoc, sinh code Server/Client, 4 phep tinh unary va server streaming bang cuu chuong.
- `GrpcSubmissionSystem`: REST o cong 5000 nhan JSON, `Submission.GrpcApi` goi `Grading.GrpcService` bang gRPC/Protobuf o cong 5101.

## Phan 2 - CalcGrpc

Chay trong thu muc `Bai5/CalcGrpc`:

```powershell
dotnet build CalcGrpc.slnx
dotnet run --project src/CalcGrpcService --urls http://localhost:5200
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

Client minh hoa:

- `Add`, `Subtract`, `Multiply`, `Divide`.
- `Divide(10, 0)` tra `InvalidArgument`.
- deadline da qua tra `DeadlineExceeded`.
- `CancellationToken` da huy tra `Cancelled`.
- `MultiplicationTable` tra 10 dong theo server streaming.

Hop dong duy nhat la `src/CalcGrpcService/Protos/calculator.proto`. File `.cs` trong `obj/` la ma tu sinh, khong sua va khong commit.

## Phan 3 - EduSubmit gRPC

Build trong thu muc `Bai5/GrpcSubmissionSystem`:

```powershell
dotnet build GrpcSubmissionSystem.slnx
```

Mo ba cua so:

```powershell
# Cua so 1
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101

# Cua so 2
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000

# Cua so 3
Invoke-RestMethod -Method Post `
  -Uri http://localhost:5000/api/submissions `
  -ContentType "application/json" `
  -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
```

Luồng dữ liệu:

```text
REST JSON :5000 -> Submission.GrpcApi -> GradingServiceClient
           -> HTTP/2 + Protobuf :5101 -> GradingService -> JSON :5000
```

`GradingUrl` duoc doc tu `appsettings.json`; moi loi `RpcException` o ranh gioi REST duoc doi thanh HTTP 503. `answerText` bi thieu duoc thay bang chuoi rong de khong tao `ArgumentNullException`.

Goi gRPC truc tiep va xem lich su:

```powershell
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101
```

BT1 `GetSubmissionHistory` dung dung ten RPC va so thu tu truong trong `grading.proto`; `GradeStore` chi la kho trong bo nho de minh hoa lich su cac lan cham trong luc dich vu dang chay.

## Giai thich thiet ke

1. `.proto` la hop dong duy nhat: `service`, `rpc`, `message` va field number duoc dung de sinh stub cho ca hai phia. Khong doi so thu tu field sau khi da phat hanh.
2. `GrpcServices="Server"` sinh `GradingServiceBase` cho dich vu; `GrpcServices="Client"` sinh `GradingServiceClient` cho API va console. API REST van la mot gRPC client o phia sau.
3. REST dung cho cua truoc vi trinh duyet va may khach de gui JSON; gRPC dung cho cua sau vi co HTTP/2, Protobuf, kieu du lieu chat va client/server stub.
4. Moi lời gọi nội bộ co deadline 3 giay va truyen cancellation token. Khi Grading khong chay, API bien tra 503 voi ma `Unavailable` thay vi de loi 500 chung chung.
5. Theo so lieu mau trong giao trinh, noi dung mot request la JSON 134 byte va Protobuf 79 byte (co 5 byte framing gRPC). Protobuf gon hon vi khong gui ten truong; gon hon khong dong nghia luon nhanh hon tren cung mot may.

## Phá thử theo tài liệu

| Thao tac | Ket qua du kien | Giai thich |
| --- | --- | --- |
| Tat `Grading.GrpcService`, gui lai REST | HTTP 503, `gRPC Unavailable` | Dich vu noi bo khong ket noi duoc |
| Doi `GradingUrl` sang `http://localhost:5999` | HTTP 503 | Sai dia chi dich vu cham |
| Mo `http://localhost:5101` bang trinh duyet | 400 HTTP/1.x / HTTP/2 only | Grading chi phuc vu HTTP/2 + gRPC |
| Xoa Kestrel `Protocols: Http2` | API 503, `HTTP_1_1_REQUIRED` | h2c can duoc ep sang HTTP/2 |
| Doi `GrpcServices="Server"` trong API | Build thieu `GradingServiceClient` | API can ma client, khong phai base server |

Khong commit `bin/`, `obj/` hoac ma generated trong `obj/`; khong upload va khong commit tu dong.
