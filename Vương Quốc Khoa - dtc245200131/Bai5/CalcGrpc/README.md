# CalcGrpc — Thực hành gRPC cơ bản (Bài 5 - Phần 2)

Dự án minh họa đầy đủ kỹ thuật lập trình gRPC trong .NET 10 từ tệp hợp đồng `calculator.proto`: sinh mã `CalculatorBase` / `CalculatorClient` bằng `Grpc.Tools`, gọi thủ tục **Unary** (4 phép tính + `Sqrt`), xử lý lỗi (`RpcException` + `StatusCode`), **Deadline**, **CancellationToken**, và **Server Streaming** (`MultiplicationTable` + `Countdown`).

---

## 1. Cấu trúc thư mục

```text
CalcGrpc/
├─ CalcGrpc.slnx
├─ .gitignore
├─ README.md
└─ src/
   ├─ CalcGrpcService/                     (máy chủ gRPC, cổng 5200, HTTP/2)
   │  ├─ Protos/calculator.proto           (hợp đồng duy nhất cho cả 2 phía)
   │  ├─ Services/CalculatorService.cs     (kế thừa Calculator.CalculatorBase)
   │  ├─ Properties/launchSettings.json    (http://localhost:5200)
   │  ├─ appsettings.json                  (Kestrel Protocols = Http2)
   │  ├─ CalcGrpcService.csproj            (Grpc.AspNetCore + GrpcServices="Server")
   │  └─ Program.cs                        (AddGrpc, MapGrpcService<CalculatorService>)
   └─ CalcGrpcClient/                      (máy khách console)
      ├─ CalcGrpcClient.csproj             (Google.Protobuf, Grpc.Net.Client, Grpc.Tools + GrpcServices="Client")
      └─ Program.cs                        (GrpcChannel -> CalculatorClient -> gọi unary, lỗi, streaming)
```

---

## 2. Hướng dẫn biên dịch và chạy

### Biên dịch Solution
```powershell
dotnet build CalcGrpc.slnx
```
*(Sau khi build, kiểm tra `src/CalcGrpcService/obj/Debug/net10.0/Protos/` và `src/CalcGrpcClient/obj/Debug/net10.0/Protos/` sẽ thấy 2 tệp sinh tự động: `Calculator.cs` và `CalculatorGrpc.cs`.)*

### Terminal 1 — Chạy máy chủ gRPC (cổng 5200)
```powershell
dotnet run --project src/CalcGrpcService --urls http://localhost:5200
```

### Terminal 2 — Chạy máy khách Console
```powershell
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

---

## 3. Kết quả chạy thực tế (2 cửa sổ)

### Ảnh minh chứng 2 cửa sổ chạy thật (Slide 40)

**Cửa sổ 1 — Máy chủ `CalcGrpcService` (cổng `5200`):**

![CalcGrpcService chạy trên cổng 5200](./anh/calcgrpc-server.jpg)

**Cửa sổ 2 — Máy khách `CalcGrpcClient`:**

![CalcGrpcClient chạy Unary, lỗi, deadline, hủy và Server Streaming](./anh/calcgrpc-client.jpg)

### Chi tiết đầu ra hai cửa sổ

### Cửa sổ 2 — Máy khách (`CalcGrpcClient`)
```text
Da ket noi den CalcGrpcService tai http://localhost:5200.
Add(10, 20) = 30
Subtract(10, 3) = 7
Multiply(7, 8) = 56
Divide(100, 4) = 25
Divide(10, 0) -> Loi RPC: InvalidArgument - Khong the chia cho 0.
Add voi deadline qua khu -> Loi RPC: DeadlineExceeded
Add bi huy -> Loi RPC: Cancelled
Sqrt(16) = 4
Sqrt(-4) -> Loi RPC: InvalidArgument - So am khong co can bac hai.

Server streaming: bang cuu chuong 7
  nhan dong  1: 7 x 1 = 7
  nhan dong  2: 7 x 2 = 14
  nhan dong  3: 7 x 3 = 21
  nhan dong  4: 7 x 4 = 28
  nhan dong  5: 7 x 5 = 35
  nhan dong  6: 7 x 6 = 42
  nhan dong  7: 7 x 7 = 49
  nhan dong  8: 7 x 8 = 56
  nhan dong  9: 7 x 9 = 63
  nhan dong 10: 7 x 10 = 70
MultiplicationTable(10) -> Loi RPC: InvalidArgument - So phai tu 1 den 9.

Server streaming voi deadline 700 ms (bang 9, moi dong 200 ms):
  nhan dong  1: 9 x 1 = 9
  nhan dong  2: 9 x 2 = 18
  nhan dong  3: 9 x 3 = 27
  nhan dong  4: 9 x 4 = 36
  -> Loi RPC: DeadlineExceeded sau 4 dong

Luyen tap Bai B: Countdown(5) voi deadline 2.5 s:
  tick: 5
  tick: 4
  tick: 3
  -> Loi RPC: DeadlineExceeded sau 3 phan tu (5, 4, 3)
```

### Cửa sổ 1 — Máy chủ (`CalcGrpcService`)
```text
Now listening on: http://localhost:5200
[Server] da gui dong 1: 7 x 1 = 7
...
[Server] da gui dong 10: 7 x 10 = 70
[Server] da gui dong 1: 9 x 1 = 9
[Server] da gui dong 2: 9 x 2 = 18
[Server] da gui dong 3: 9 x 3 = 27
[Server] da gui dong 4: 9 x 4 = 36
[Server] Service method MultiplicationTable canceled
[Server] Countdown: 5
[Server] Countdown: 4
[Server] Countdown: 3
[Server] Service method Countdown canceled
```

---

## 4. Bảng phá thử CalcGrpc (Dự đoán trước — Chạy thật — Giải thích)

| Thao tác | Dự đoán trước khi chạy | Kết quả thật (đã chạy / đối chiếu) | Giải thích |
|---|---|---|---|
| Gọi HTTP/1.1 `GET http://localhost:5200/` | Lỗi `400 Bad Request` vì endpoint chỉ nhận HTTP/2 | `STATUS: 400` (Kestrel từ chối yêu cầu HTTP/1.x trên endpoint HTTP/2 only) | Khối `Kestrel.EndpointDefaults.Protocols = "Http2"` ép cổng 5200 chỉ giao tiếp bằng HTTP/2. |
| Tắt `CalcGrpcService` rồi chạy `CalcGrpcClient` | Máy khách nhận `RpcException` mã `Unavailable` | `Loi ket noi gRPC: Unavailable - Error connecting to subchannel.` | Không có tiến trình nào lắng nghe ở địa chỉ đích; `RpcException` bắt gọn lỗi mạng mà không sập chương trình. |
| Gọi `Divide(10, 0)` | Trả lỗi `InvalidArgument` kèm thông báo không chia được cho 0 | `Divide(10, 0) -> Loi RPC: InvalidArgument - Khong the chia cho 0.` | Máy chủ ném `RpcException(StatusCode.InvalidArgument, ...)` truyền nguyên vẹn mã và chi tiết về máy khách. |
| Gọi `MultiplicationTable` với `Number = 10` | Bị từ chối bằng `InvalidArgument` vì ngoài khoảng 1..9 | `MultiplicationTable(10) -> Loi RPC: InvalidArgument - So phai tu 1 den 9.` | Máy chủ kiểm tra tính hợp lệ đầu vào trước khi ghi vào `responseStream`. |
| Gọi `MultiplicationTable(9, 200ms)` với `deadline = 700ms` | Chỉ nhận khoảng 3–4 dòng đầu rồi dừng vì hết hạn | Nhận đúng `4` dòng (`9 x 1` đến `9 x 4`), sau đó `DeadlineExceeded`; máy chủ ghi `Service method MultiplicationTable canceled` | Deadline được lan truyền sang `context.CancellationToken` phía máy chủ để dừng sớm luồng gửi. |
| Xóa khối `"Kestrel"` (`Protocols: Http2`) trong `appsettings.json` khi dùng `http://` | Máy khách báo lỗi giao thức `Internal` (`HTTP_1_1_REQUIRED`) | `StatusCode.Internal` (`HTTP_1_1_REQUIRED`) khi chạy không TLS | Không có TLS thì Kestrel không tự đàm phán ALPN sang HTTP/2; bắt buộc khai báo `"Protocols": "Http2"`. |
| Đổi số thứ tự trường ở `.proto` phía máy khách (`a = 2; b = 1`) | Không báo lỗi nhưng giá trị `a`, `b` bị hoán đổi im lặng | `Subtract(10, 3) = -7`, `Divide(100, 4) = 0.04` | Protobuf chỉ gửi **số thứ tự trường** trên dây, không gửi tên trường; đổi tên giữ số thì vẫn đúng, đổi số sẽ sai dữ liệu im lặng. |
