using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";

using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);

var subtractReply = await client.SubtractAsync(new CalcRequest { A = 10, B = 3 });
Console.WriteLine($"Subtract(10, 3) = {subtractReply.Result}");
var divideReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
Console.WriteLine($"Divide(100, 4) = {divideReply.Result}");
var sqrtReply = await client.SqrtAsync(new SqrtRequest { Value = 16 });
Console.WriteLine($"Sqrt(16) = {sqrtReply.Result}");
try
{
    await client.SqrtAsync(new SqrtRequest { Value = -4 });
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"Sqrt(-4): {ex.StatusCode} - {ex.Status.Detail}");
}

var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {addReply.Result}");

var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");

try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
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

Console.WriteLine("Server streaming: bang cuu chuong 7");
using var call = client.MultiplicationTable(
    new TableRequest { Number = 7, DelayMs = 200 });

await foreach (var row in call.ResponseStream.ReadAllAsync())
{
    Console.WriteLine($"Nhan dong {row.Step}: {row.Line}");
}

Console.WriteLine("Bang cuu chuong 9 voi deadline 700 ms");
var receivedRows = 0;

try
{
    using var timedCall = client.MultiplicationTable(
        new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));

    await foreach (var row in timedCall.ResponseStream.ReadAllAsync())
    {
        receivedRows++;
        Console.WriteLine($"Nhan dong {row.Step}: {row.Line}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode} sau {receivedRows} dong");
}

try
{
    using var invalidCall = client.MultiplicationTable(new TableRequest { Number = 10 });
    await foreach (var row in invalidCall.ResponseStream.ReadAllAsync())
        Console.WriteLine(row.Line);
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"Bang 10: {ex.StatusCode}");
}

try
{
    using var countdown = client.Countdown(
        new CountdownRequest { From = 5 },
        deadline: DateTime.UtcNow.AddMilliseconds(2500));
    await foreach (var tick in countdown.ResponseStream.ReadAllAsync())
        Console.WriteLine($"Countdown: {tick.Value}");
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Countdown: {ex.StatusCode}");
}
