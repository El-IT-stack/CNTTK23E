using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);

try
{
    Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.");

    var add = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
    Console.WriteLine($"Add(10, 20) = {add.Result}");

    var multiply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
    Console.WriteLine($"Multiply(7, 8) = {multiply.Result}");

    var divide = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
    Console.WriteLine($"Divide(100, 4) = {divide.Result}");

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
        Console.WriteLine("Add voi deadline qua khu -> Loi RPC: DeadlineExceeded");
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
        Console.WriteLine("Add bi huy -> Loi RPC: Cancelled");
    }

    var sqrt = await client.SqrtAsync(new SqrtRequest { Value = 16 });
    Console.WriteLine($"Sqrt(16) = {sqrt.Result}");

    try
    {
        await client.SqrtAsync(new SqrtRequest { Value = -4 });
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"Sqrt(-4) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
    }

    Console.WriteLine("Server streaming: bang cuu chuong 7");
    using var tableCall = client.MultiplicationTable(
        new TableRequest { Number = 7, DelayMs = 200 });
    await foreach (var row in tableCall.ResponseStream.ReadAllAsync())
        Console.WriteLine($"nhan dong {row.Step}: {row.Line}");

    Console.WriteLine("Server streaming: countdown 5 giay voi deadline 2500ms");
    try
    {
        using var countdownCall = client.Countdown(
            new CountdownRequest { From = 5 },
            deadline: DateTime.UtcNow.AddMilliseconds(2500));
        await foreach (var tick in countdownCall.ResponseStream.ReadAllAsync())
            Console.WriteLine($"Countdown: {tick.Value}");
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"Countdown deadline -> Loi RPC: {ex.StatusCode}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}
