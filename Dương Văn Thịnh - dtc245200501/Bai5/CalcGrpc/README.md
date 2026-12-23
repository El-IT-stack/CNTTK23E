# CalcGrpc practice project

The calculator practice from the earlier lecture section supports unary Add, Subtract, Multiply, Divide and Sqrt calls, plus server-streaming Countdown.

Run the service and client in separate terminals from the `CalcGrpc` directory:

```powershell
dotnet run --project src/CalcGrpcService --launch-profile https
dotnet run --project src/CalcGrpcClient
```

Additional RPC examples:

```powershell
dotnet run --project src/CalcGrpcClient -- sqrt 81
dotnet run --project src/CalcGrpcClient -- countdown 5
```

`Countdown` defaults to a 2.5 second client deadline. You can override it with `countdown <n> [serverUrl] [deadlineMs]`.
