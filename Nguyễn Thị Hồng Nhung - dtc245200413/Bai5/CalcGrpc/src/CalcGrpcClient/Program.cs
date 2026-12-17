using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);

// 1. Unary co ban
var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {addReply.Result}");

var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");

var divReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
Console.WriteLine($"Divide(100, 4) = {divReply.Result}");

// 2. Buoc 7: Ba co che chong treo
try { await client.DivideAsync(new CalcRequest { A = 10, B = 0 }); }
catch (RpcException ex)
{
    Console.WriteLine($"Divide(10, 0) -> Loi RPC: {ex.StatusCode}\n  - {ex.Status.Detail}");
}

try
{
    await client.AddAsync(new CalcRequest { A = 1, B = 2 },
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
    await client.AddAsync(new CalcRequest { A = 3, B = 4 },
        cancellationToken: cts.Token);
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
{
    Console.WriteLine($"Add bi huy -> Loi RPC: {ex.StatusCode}");
}

// 3. Buoc 8: Server streaming bang cuu chuong 7
Console.WriteLine("\nServer streaming: bang cuu chuong 7");
using var call7 = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 });
await foreach (var row in call7.ResponseStream.ReadAllAsync())
{
    Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");
}

// 4. Luong co deadline 700 ms, moi dong 200 ms (bang 9)
Console.WriteLine("\nLuong co deadline 700 ms (bang 9):");
int count = 0;
try
{
    using var call9 = client.MultiplicationTable(
        new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));
    await foreach (var row in call9.ResponseStream.ReadAllAsync())
    {
        count++;
        Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"  -> Loi RPC: {ex.StatusCode} sau {count} dong");
}
// 5. Luyen tap mo rong: Sqrt & Countdown
Console.WriteLine("\n--- Luyen tap: Sqrt & Countdown ---");
var sqrtOk = await client.SqrtAsync(new SqrtRequest { Value = 16 });
Console.WriteLine($"Sqrt(16) = {sqrtOk.Result}");

try
{
    await client.SqrtAsync(new SqrtRequest { Value = -4 });
}
catch (RpcException ex)
{
    Console.WriteLine($"Sqrt(-4) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

Console.WriteLine("Countdown tu 5 voi deadline 2.5s:");
try
{
    using var cdCall = client.Countdown(
        new CountdownRequest { From = 5 },
        deadline: DateTime.UtcNow.AddSeconds(2.5));
    await foreach (var tick in cdCall.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"  Countdown: {tick.Value}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"  -> Loi RPC: {ex.StatusCode}");
}
