using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0
    ? args[0] : "http://localhost:5200";

// 1. Tao kenh ket noi
using var channel = GrpcChannel.ForAddress(serverUrl);

// 2. Tao client
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.");

// 3. Goi cac thu tuc

var addReply = await client.AddAsync(
    new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {addReply.Result}");

var subReply = await client.SubtractAsync(
    new CalcRequest { A = 10, B = 3 });
Console.WriteLine($"Subtract(10, 3) = {subReply.Result}");

var mulReply = await client.MultiplyAsync(
    new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");

var divReply = await client.DivideAsync(
    new CalcRequest { A = 100, B = 4 });
Console.WriteLine($"Divide(100, 4) = {divReply.Result}");
// Xu ly loi chia cho 0
try
{
    await client.DivideAsync(
        new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex)
{
    Console.WriteLine(
        $"Divide(10, 0) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}
// Kiem tra deadline
try
{
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException ex)
    when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine(
        $"Add voi deadline qua khu -> Loi RPC: {ex.StatusCode}");
}
// Huy yeu cau
using var cts = new CancellationTokenSource();

cts.Cancel();

try
{
    await client.AddAsync(
        new CalcRequest { A = 3, B = 4 },
        cancellationToken: cts.Token);
}
catch (RpcException ex)
    when (ex.StatusCode == StatusCode.Cancelled)
{
    Console.WriteLine(
        $"Add bi huy -> Loi RPC: {ex.StatusCode}");
}
// Server streaming
Console.WriteLine("\nServer streaming: bang cuu chuong 7");

using var call = client.MultiplicationTable(
    new TableRequest
    {
        Number = 7,
        DelayMs = 200
    });

await foreach (var row in call.ResponseStream.ReadAllAsync())
{
    Console.WriteLine($"nhan dong {row.Step}: {row.Line}");
}
// Server streaming co deadline
Console.WriteLine("\nServer streaming voi deadline 700 ms");

int received = 0;

try
{
    using var deadlineCall = client.MultiplicationTable(
        new TableRequest
        {
            Number = 9,
            DelayMs = 200
        },
        deadline: DateTime.UtcNow.AddMilliseconds(700));

    await foreach (var row in
        deadlineCall.ResponseStream.ReadAllAsync())
    {
        received++;

        Console.WriteLine(
            $"nhan dong {row.Step}: {row.Line}");
    }
}
catch (RpcException ex)
    when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine(
        $"Loi RPC: {ex.StatusCode} sau {received} dong");
}