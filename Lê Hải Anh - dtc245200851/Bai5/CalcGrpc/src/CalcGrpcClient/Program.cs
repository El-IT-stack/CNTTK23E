using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);

try
{
    var add = await client.AddAsync(new CalcRequest { A = 10, B = 20 },
        deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.");
    Console.WriteLine($"Add(10, 20) = {add.Result}");
    var subtract = await client.SubtractAsync(new CalcRequest { A = 10, B = 3 },
        deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"Subtract(10, 3) = {subtract.Result}");
    var multiply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 },
        deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"Multiply(7, 8) = {multiply.Result}");
    var divide = await client.DivideAsync(new CalcRequest { A = 100, B = 4 },
        deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"Divide(100, 4) = {divide.Result}");
}
catch (RpcException exception)
{
    Console.Error.WriteLine($"Loi ket noi RPC: {exception.StatusCode} - {exception.Status.Detail}");
    Environment.ExitCode = 1;
    return;
}

try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 },
        deadline: DateTime.UtcNow.AddSeconds(3));
}
catch (RpcException exception) when (exception.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"Divide(10, 0) -> Loi RPC: {exception.StatusCode} - {exception.Status.Detail}");
}

try
{
    await client.AddAsync(new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException exception) when (exception.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Add voi deadline qua khu -> Loi RPC: {exception.StatusCode}");
}

using var cancellation = new CancellationTokenSource();
cancellation.Cancel();
try
{
    await client.AddAsync(new CalcRequest { A = 3, B = 4 }, cancellationToken: cancellation.Token);
}
catch (RpcException exception) when (exception.StatusCode == StatusCode.Cancelled)
{
    Console.WriteLine($"Add bi huy -> Loi RPC: {exception.StatusCode}");
}

Console.WriteLine("Server streaming: bang cuu chuong 7");
using (var call = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 },
    deadline: DateTime.UtcNow.AddSeconds(10)))
{
    await foreach (var row in call.ResponseStream.ReadAllAsync())
        Console.WriteLine($"nhan dong {row.Step,2}: {row.Line}");
}

Console.WriteLine("Luong co deadline 700 ms, moi dong 200 ms");
var received = 0;
try
{
    using var call = client.MultiplicationTable(new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));
    await foreach (var row in call.ResponseStream.ReadAllAsync())
    {
        received++;
        Console.WriteLine($"nhan dong {row.Step,2}: {row.Line}");
    }
}
catch (RpcException exception) when (exception.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Loi RPC: {exception.StatusCode} sau {received} dong");
}
