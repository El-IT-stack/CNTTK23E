# CalcGrpc — Phần 2

CalcGrpc minh họa cách dùng hợp đồng `.proto` làm nguồn sinh mã cho máy chủ và máy khách. Mã nghiệp vụ chỉ được viết trong `CalculatorService` và chương trình console.

## Cấu trúc

- `src/CalcGrpcService/Protos/calculator.proto`: năm thủ tục RPC và các message dùng chung.
- `src/CalcGrpcService/Services/CalculatorService.cs`: bốn phép tính unary, kiểm tra đầu vào và server streaming.
- `src/CalcGrpcClient/Program.cs`: tạo channel/client, gọi RPC và đọc luồng.
- Project server khai báo `GrpcServices="Server"`; project client tham chiếu chính tệp `.proto` đó với `GrpcServices="Client"`. Grpc.Tools sinh message, `CalculatorBase` và `CalculatorClient` trong `obj/` khi build.

## Build và chạy

Cần .NET 10 SDK. Từ thư mục `CalcGrpc`:

```powershell
dotnet build CalcGrpc.slnx
```

Mở hai terminal. Terminal 1 chạy máy chủ:

```powershell
dotnet run --project src/CalcGrpcService --urls http://localhost:5200
```

Terminal 2 chạy máy khách:

```powershell
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

Kết quả đã chạy: `Add(10, 20) = 30`, `Subtract(10, 3) = 7`, `Multiply(7, 8) = 56`, `Divide(100, 4) = 25`; phép chia cho 0 trả `InvalidArgument`. Máy khách nhận đủ 10 dòng bảng cửu chương 7. Luồng bảng cửu chương 9 với deadline 700 ms nhận 4 dòng rồi trả `DeadlineExceeded`.

## Năm câu hỏi thiết kế

1. **Ranh giới:** đây là ví dụ máy khách console gọi một dịch vụ nội bộ. Lời gọi gRPC dùng HTTP/2 và Protobuf.
2. **Thủ tục:** `Add`, `Subtract`, `Multiply`, `Divide` là unary. `MultiplicationTable` là server streaming: một yêu cầu, nhiều dòng phản hồi.
3. **Thông điệp:** `CalcRequest` có `a = 1`, `b = 2`; `CalcReply` có `result = 1`. `TableRequest` có `number = 1`, `delay_ms = 2`; `TableRow` có `step = 1`, `line = 2`. Không đổi số thứ tự trường sau khi đã phát hành hợp đồng.
4. **Lỗi và thời gian:** chia cho 0 và số bảng ngoài 1–9 trả `InvalidArgument`. Máy khách minh họa `DeadlineExceeded` và `Cancelled`; server streaming truyền cancellation token để dừng công việc khi client hủy.
5. **Kết nối:** dịch vụ nghe tại `http://localhost:5200`; `appsettings.json` ép Kestrel dùng HTTP/2 vì ví dụ chạy không TLS. Tệp `.proto` nằm trong project server và được cả hai project dùng.

## Phá thử đã chạy

| Thao tác | Dự đoán trước khi chạy | Kết quả thực tế | Giải thích |
| --- | --- | --- | --- |
| Chia `10 / 0` | `InvalidArgument` | `InvalidArgument - Khong the chia cho 0.` | Dịch vụ biểu diễn lỗi nghiệp vụ bằng `RpcException`. |
| Gọi với deadline đã hết hạn | `DeadlineExceeded` | `DeadlineExceeded` | Deadline được kiểm tra ở lời gọi gRPC. |
| Hủy lời gọi với token đã hủy | `Cancelled` | `Cancelled` | Client stub không tiếp tục chờ kết quả đã bị hủy. |
| Yêu cầu bảng số 10 | `InvalidArgument` | `InvalidArgument - So phai tu 1 den 9.` | Máy chủ kiểm tra miền đầu vào. |
| Bảng số 9, deadline 700 ms, trễ 200 ms/dòng | Luồng bị cắt trước 10 dòng | Nhận 4 dòng rồi `DeadlineExceeded` | Các dòng đã nhận vẫn dùng được; server dừng khi deadline truyền sang context hết hạn. |
| Mở cổng 5200 bằng HTTP/1.x | HTTP 400 | HTTP 400 Bad Request | Endpoint không TLS chỉ nhận HTTP/2. |

Phép thử HTTP/1.x và các phép thử lỗi trên là kiểm tra cục bộ trong lúc chạy bài; không cần REST Client để gọi gRPC.
