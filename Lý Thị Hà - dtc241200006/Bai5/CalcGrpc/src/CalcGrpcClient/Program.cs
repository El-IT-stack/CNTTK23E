using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";

// 1. Tao kenh toi may chu gRPC
using var channel = GrpcChannel.ForAddress(serverUrl);
// 2. Tao client SINH tu calculator.proto
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.");
Console.WriteLine();

// ==============================================================
// Buoc 6: Goi 4 thu tuc Unary (Add, Subtract, Multiply, Divide)
// ==============================================================
Console.WriteLine("=== 1. Goi Unary (4 phep tinh) ===");
try
{
    var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
    Console.WriteLine($"Add(10, 20) = {addReply.Result}");

    var subReply = await client.SubtractAsync(new CalcRequest { A = 10, B = 3 });
    Console.WriteLine($"Subtract(10, 3) = {subReply.Result}");

    var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
    Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");

    var divReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
    Console.WriteLine($"Divide(100, 4) = {divReply.Result}");
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi RPC khi goi Unary: {ex.StatusCode} - {ex.Status.Detail}");
}

// ==============================================================
// Buoc 7: Xu ly loi (InvalidArgument), Deadline va Huy (Cancelled)
// ==============================================================
Console.WriteLine();
Console.WriteLine("=== 2. Ma loi, Deadline va Huy yeu cau ===");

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
catch (RpcException ex)
{
    Console.WriteLine($"Add voi deadline qua khu -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

using (var cts = new CancellationTokenSource())
{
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
    catch (RpcException ex)
    {
        Console.WriteLine($"Add bi huy -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
    }
}

// ==============================================================
// Buoc 8: Server streaming (Bang cuu chuong + Deadline cat luong)
// ==============================================================
Console.WriteLine();
Console.WriteLine("=== 3. Server streaming: bang cuu chuong 7 (delay 200 ms) ===");
try
{
    using var call = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 });
    await foreach (var row in call.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"  -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

Console.WriteLine();
Console.WriteLine("=== 4. Server streaming: bang cuu chuong 9 voi deadline 700 ms (delay 200 ms) ===");
var receivedCount = 0;
try
{
    using var callWithDeadline = client.MultiplicationTable(
        new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));

    await foreach (var row in callWithDeadline.ResponseStream.ReadAllAsync())
    {
        receivedCount++;
        Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"  -> Loi RPC: {ex.StatusCode} sau {receivedCount} dong");
}

Console.WriteLine();
Console.WriteLine("=== 5. Pha thu: MultiplicationTable voi Number = 10 ===");
try
{
    using var badTable = client.MultiplicationTable(new TableRequest { Number = 10, DelayMs = 100 });
    await foreach (var row in badTable.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"  nhan dong {row.Step}: {row.Line}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"MultiplicationTable(10) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// ==============================================================
// Luyen tap Bai A & Bai B (Slide 45-46): Sqrt va Countdown
// ==============================================================
Console.WriteLine();
Console.WriteLine("=== 6. Luyen tap Bai A: Sqrt(16) va Sqrt(-4) ===");
try
{
    var sqrtOk = await client.SqrtAsync(new SqrtRequest { Value = 16 });
    Console.WriteLine($"Sqrt(16) = {sqrtOk.Result}");
}
catch (RpcException ex)
{
    Console.WriteLine($"Sqrt(16) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

try
{
    await client.SqrtAsync(new SqrtRequest { Value = -4 });
}
catch (RpcException ex)
{
    Console.WriteLine($"Sqrt(-4) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

Console.WriteLine();
Console.WriteLine("=== 7. Luyen tap Bai B: Countdown(5) voi deadline 2.5 giay ===");
var ticks = new List<int>();
try
{
    using var countdownCall = client.Countdown(
        new CountdownRequest { From = 5 },
        deadline: DateTime.UtcNow.AddMilliseconds(2500));

    await foreach (var tick in countdownCall.ResponseStream.ReadAllAsync())
    {
        ticks.Add(tick.Value);
        Console.WriteLine($"  tick: {tick.Value}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"  -> Loi RPC: {ex.StatusCode} (da nhan {ticks.Count} phan tu: {string.Join(", ", ticks)})");
}
