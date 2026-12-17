# CalcGrpc - bai thuc hanh gRPC

Project follows the `CalcGrpc` section of the Bai 5 lecture. The gRPC contract is shared by the server and client; `Grpc.Tools` generates the C# classes at build time.

## 1. Project layout

```text
CalcGrpc/
  CalcGrpc.slnx
  src/
    CalcGrpcService/
      Protos/calculator.proto
      Services/CalculatorService.cs
      Program.cs
    CalcGrpcClient/
      Program.cs
```

## 2. Define the contract

`calculator.proto` declares the `Calculator` service, unary request/reply messages, and server-streaming messages. The service includes `Add`, `Subtract`, `Multiply`, `Divide`, and `Sqrt`, plus the server streams `MultiplicationTable` and `Countdown`.

## 3. Generate server and client classes

Both project files include `calculator.proto` with the appropriate `GrpcServices` value:

- Service: `GrpcServices="Server"` creates the base service class.
- Client: `GrpcServices="Client"` creates the typed client.

Run `dotnet build` from this directory. Generated files are placed under each project's `obj` directory; do not edit generated files.

## 4. Implement the service

`CalculatorService` derives from the generated `Calculator.CalculatorBase`. Unary methods return one `CalcReply`. `Divide` returns `InvalidArgument` for a zero divisor, and `Sqrt` returns `InvalidArgument` for a negative value. Streaming methods write rows one at a time and observe the RPC cancellation token.

## 5. Configure HTTP/2

The service calls `AddGrpc` and `MapGrpcService<CalculatorService>()`. `appsettings.json` configures Kestrel to use HTTP/2. The local HTTP endpoint is `http://localhost:5200`.

## 6. Run the server and client

Open two terminals in the `CalcGrpc` directory.

Terminal 1:

```powershell
dotnet run --project src/CalcGrpcService --urls http://localhost:5200
```

Terminal 2:

```powershell
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

The client prints results for all four arithmetic operations, a successful and rejected square root, the multiplication table for 7, and a countdown stream stopped by its deadline. It also demonstrates divide-by-zero, an expired unary deadline, and a cancelled call.

## 7. Expected key output

```text
Add(10, 20) = 30
Subtract(10, 3) = 7
Multiply(7, 8) = 56
Divide(100, 4) = 25
Divide(10, 0) failed: InvalidArgument - Khong the chia cho 0.
Sqrt(81) = 9
Deadline example: DeadlineExceeded
Cancellation example: Cancelled
```

The multiplication table prints ten rows. The countdown prints values until its deadline is reached.

## 8. Build and run checks

```powershell
dotnet restore CalcGrpc.slnx
dotnet build CalcGrpc.slnx
```

Keep the server running while the client runs. If the client reports `Unavailable`, confirm the service is listening on port 5200 and that both processes use the same URL.
