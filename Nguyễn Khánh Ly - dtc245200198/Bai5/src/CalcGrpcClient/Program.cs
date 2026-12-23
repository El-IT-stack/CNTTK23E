using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";

// 1. Kenh toi may chu
using var channel = GrpcChannel.ForAddress(serverUrl);
// 2. Client sinh tu .proto
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.\n");

// === A1: Bon phep tinh co ban ===
Console.WriteLine("=== 1. Bon phep tinh (Unary) ===");
var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {addReply.Result}");

var subReply = await client.SubtractAsync(new CalcRequest { A = 10, B = 3 });
Console.WriteLine($"Subtract(10, 3) = {subReply.Result}");

var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");

var divReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
Console.WriteLine($"Divide(100, 4) = {divReply.Result}");

// === A2: Ma loi, Deadline, CancellationToken ===
Console.WriteLine("\n=== 2. Ma loi, Deadline va CancellationToken ===");
try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex)
{
    Console.WriteLine($"Divide(10, 0) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

try
{
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Add voi deadline qua khu -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

using var cts = new CancellationTokenSource();
cts.Cancel();
try
{
    await client.AddAsync(
        new CalcRequest { A = 3, B = 4 },
        cancellationToken: cts.Token);
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
{
    Console.WriteLine($"Add bi huy (CancellationToken) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// === A3: Server Streaming ===
Console.WriteLine("\n=== 3. Server streaming: bang cuu chuong 7 (200 ms/dong) ===");
using (var streamCall = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 }))
{
    await foreach (var row in streamCall.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"nhan dong {row.Step,2}: {row.Line}");
    }
}

Console.WriteLine("\n=== 4. Server streaming voi Number = 10 (kiem tra InvalidArgument) ===");
try
{
    using var invalidStreamCall = client.MultiplicationTable(new TableRequest { Number = 10, DelayMs = 200 });
    await foreach (var row in invalidStreamCall.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"nhan dong {row.Step,2}: {row.Line}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"MultiplicationTable(10) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

Console.WriteLine("\n=== 5. Server streaming voi deadline 700 ms (bang 9, 200 ms/dong) ===");
var receivedCount = 0;
try
{
    using var deadlineStreamCall = client.MultiplicationTable(
        new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));
    await foreach (var row in deadlineStreamCall.ResponseStream.ReadAllAsync())
    {
        receivedCount++;
        Console.WriteLine($"nhan dong {row.Step,2}: {row.Line}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"-> Loi RPC: {ex.StatusCode} sau {receivedCount} dong");
}
