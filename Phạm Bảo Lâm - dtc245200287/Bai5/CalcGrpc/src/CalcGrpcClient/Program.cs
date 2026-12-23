using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
Console.WriteLine($"Ket noi toi CalcGrpcService tai {serverUrl}");

using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);

try
{
    var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
    Console.WriteLine($"Add(10, 20) = {addReply.Result}");

    var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
    Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");

    var divReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
    Console.WriteLine($"Divide(100, 4) = {divReply.Result}");

    try
    {
        await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
    }

    try
    {
        await client.AddAsync(
            new CalcRequest { A = 1, B = 2 },
            deadline: DateTime.UtcNow.AddMilliseconds(-1));
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"Deadline qua khu -> Loi RPC: {ex.StatusCode}");
    }

    using var cts = new CancellationTokenSource();
    cts.Cancel();
    try
    {
        await client.AddAsync(new CalcRequest { A = 3, B = 4 }, cancellationToken: cts.Token);
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"Bi huy -> Loi RPC: {ex.StatusCode}");
    }

    Console.WriteLine("Server streaming: bang cuu chuong 7");
    using var call7 = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 150 });
    await foreach (var row in call7.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"nhan dong {row.Step}: {row.Line}");
    }

    Console.WriteLine("Luong co deadline 500 ms, moi dong 200 ms (bang 9)");
    try
    {
        using var call9 = client.MultiplicationTable(
            new TableRequest { Number = 9, DelayMs = 200 },
            deadline: DateTime.UtcNow.AddMilliseconds(500));

        await foreach (var row in call9.ResponseStream.ReadAllAsync())
        {
            Console.WriteLine($"nhan dong {row.Step}: {row.Line}");
        }
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"Luong dung som -> Loi RPC: {ex.StatusCode}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi goi gRPC: {ex.StatusCode} - {ex.Status.Detail}");
}
