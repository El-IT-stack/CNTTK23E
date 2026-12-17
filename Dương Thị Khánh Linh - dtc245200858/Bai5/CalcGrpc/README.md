# CalcGrpc

## 1. Gioi thieu

Ung dung minh hoa giao tiep giua Client va Server bang gRPC trong .NET 10.

Cac chuc nang:
- Cong, tru, nhan, chia.
- Xu ly loi khi chia cho 0.
- Xu ly Deadline.
- Xu ly Cancellation.
- Server Streaming: gui bang nhan tu Server den Client.

## 2. Cau truc du an

- `src/CalcGrpcService`: gRPC Server.
- `src/CalcGrpcClient`: gRPC Client.
- `anh`: Anh minh chung ket qua chay.

## 3. Cach chay

### Buoc 1: Khoi dong Server

Mo Terminal thu nhat tai thu muc CalcGrpc:

```powershell
dotnet run --project src/CalcGrpcService --urls http://localhost:5200
```

### Buoc 2: Khoi dong Client

Mo Terminal thu hai tai thu muc CalcGrpc:

```powershell
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

## 4. Ket qua

Client nhan ket qua cac phep tinh, cac loi RPC va 10 dong cua bang nhan 7.

### Anh minh chung Client

![Client Streaming](anh/client-streaming.png)

### Anh minh chung Server

![Server Streaming](anh/server-streaming.png)