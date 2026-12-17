using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";

// 1. Kenh toi may chu
using var channel = GrpcChannel.ForAddress(serverUrl);
// 2. Client SINH tu .proto
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.");

// 3. Goi Unary
var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {addReply.Result}");

var subReply = await client.SubtractAsync(new CalcRequest { A = 10, B = 3 });
Console.WriteLine($"Subtract(10, 3) = {subReply.Result}");

var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");

var divReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
Console.WriteLine($"Divide(100, 4) = {divReply.Result}");

// 4. Xu ly loi RpcException
try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex)
{
    Console.WriteLine($"Divide(10, 0) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// 5. Deadline qua khu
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

// 6. Huy yeu cau bang CancellationToken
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

// 7. Server streaming: bang cuu chuong 7
Console.WriteLine("\nServer streaming: bang cuu chuong 7");
using (var call = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 }))
{
    await foreach (var row in call.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"nhan dong {row.Step,2}: {row.Line}");
    }
}

// 8. Server streaming bi cat boi deadline 700 ms
Console.WriteLine("\nServer streaming: bang cuu chuong 9 voi deadline 700 ms");
var receivedCount = 0;
try
{
    using var call = client.MultiplicationTable(
        new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));

    await foreach (var row in call.ResponseStream.ReadAllAsync())
    {
        receivedCount++;
        Console.WriteLine($"nhan dong {row.Step,2}: {row.Line}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($" -> Loi RPC: {ex.StatusCode} sau {receivedCount} dong");
}

// 9. Server streaming voi tham so khong hop le (Number = 10)
try
{
    using var call = client.MultiplicationTable(new TableRequest { Number = 10, DelayMs = 100 });
    await foreach (var row in call.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine(row.Line);
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"MultiplicationTable(10) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// 10. Luyen tap Bai A: Sqrt
var sqrtReply = await client.SqrtAsync(new SqrtRequest { Value = 16 });
Console.WriteLine($"\nSqrt(16) = {sqrtReply.Result}");
try
{
    await client.SqrtAsync(new SqrtRequest { Value = -4 });
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"Sqrt(-4) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// 11. Luyen tap Bai B: Countdown(5) voi deadline 2.5 giay
Console.WriteLine("\nCountdown(5) voi deadline 2.5s:");
var tickCount = 0;
try
{
    using var call = client.Countdown(
        new CountdownRequest { From = 5 },
        deadline: DateTime.UtcNow.AddSeconds(2.5));

    await foreach (var tick in call.ResponseStream.ReadAllAsync())
    {
        tickCount++;
        Console.WriteLine($"tick: {tick.Value}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($" -> Loi RPC: {ex.StatusCode} sau {tickCount} phan tu");
}
