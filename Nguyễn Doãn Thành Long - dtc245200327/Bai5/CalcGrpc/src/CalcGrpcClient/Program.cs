using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";

// 1. Kenh ket noi toi may chu gRPC
using var channel = GrpcChannel.ForAddress(serverUrl);
// 2. Client stub duoc sinh tu calculator.proto
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.");
Console.WriteLine();

// 3. Goi cac thu tuc Unary
var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {addReply.Result}");

var subReply = await client.SubtractAsync(new CalcRequest { A = 10, B = 3 });
Console.WriteLine($"Subtract(10, 3) = {subReply.Result}");

var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");

var divReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
Console.WriteLine($"Divide(100, 4) = {divReply.Result}");

// Buoc 7: Ba co che chong treo - Ma loi, Deadline, Huy yeu cau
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
    Console.WriteLine($"Add voi deadline qua khu -> Loi RPC: {ex.StatusCode}");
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
    Console.WriteLine($"Add bi huy -> Loi RPC: {ex.StatusCode}");
}

// Buoc 8: Server streaming - Bang cuu chuong 7
Console.WriteLine();
Console.WriteLine("Server streaming: bang cuu chuong 7");
using (var call = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 }))
{
    await foreach (var row in call.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");
    }
}

// Server streaming voi deadline 700 ms (cat giua chung)
Console.WriteLine();
Console.WriteLine("Server streaming: bang cuu chuong 9 (deadline 700 ms, moi dong 200 ms)");
var receivedRows = 0;
try
{
    using var call = client.MultiplicationTable(
        new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));

    await foreach (var row in call.ResponseStream.ReadAllAsync())
    {
        receivedRows++;
        Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"  -> Loi RPC: {ex.StatusCode} sau {receivedRows} dong");
}

// Kiem tra du lieu khong hop le trong streaming
try
{
    using var badCall = client.MultiplicationTable(new TableRequest { Number = 10, DelayMs = 0 });
    await foreach (var _ in badCall.ResponseStream.ReadAllAsync()) { }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"MultiplicationTable(10) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// Luyen tap Bai A: Sqrt
Console.WriteLine();
Console.WriteLine("Luyen tap Bai A (Sqrt):");
var sqrtOk = await client.SqrtAsync(new SqrtRequest { Value = 16 });
Console.WriteLine($"Sqrt(16) = {sqrtOk.Result}");

try
{
    await client.SqrtAsync(new SqrtRequest { Value = -4 });
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"Sqrt(-4) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// Luyen tap Bai B: Countdown voi deadline 2.5s
Console.WriteLine();
Console.WriteLine("Luyen tap Bai B (Countdown tu 5, deadline 2500 ms):");
var ticks = 0;
try
{
    using var countdownCall = client.Countdown(
        new CountdownRequest { From = 5 },
        deadline: DateTime.UtcNow.AddMilliseconds(2500));

    await foreach (var tick in countdownCall.ResponseStream.ReadAllAsync())
    {
        ticks++;
        Console.WriteLine($"  tick: {tick.Value}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"  -> Loi RPC: {ex.StatusCode} sau {ticks} phan tu");
}
