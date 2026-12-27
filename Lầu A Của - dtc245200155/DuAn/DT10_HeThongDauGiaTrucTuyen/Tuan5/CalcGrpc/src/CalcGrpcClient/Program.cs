using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverAddress = args.FirstOrDefault() ?? "http://localhost:5200";
using var channel = GrpcChannel.ForAddress(serverAddress);
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine("===== 1. KIEM TRA 4 PHEP TOAN =====");
try
{
    var add = await client.AddAsync(new CalcRequest { A = 10, B = 5 });
    var sub = await client.SubtractAsync(new CalcRequest { A = 10, B = 5 });
    var mul = await client.MultiplyAsync(new CalcRequest { A = 10, B = 5 });
    var div = await client.DivideAsync(new CalcRequest { A = 10, B = 2 });

    Console.WriteLine($"10 + 5 = {add.Result}");
    Console.WriteLine($"10 - 5 = {sub.Result}");
    Console.WriteLine($"10 * 5 = {mul.Result}");
    Console.WriteLine($"10 / 2 = {div.Result}");
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi gRPC: {ex.StatusCode} - {ex.Status.Detail}");
}

Console.WriteLine("\n===== 2. KIEM TRA LOI CHIA CHO 0 =====");
try
{
    var divide = await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
    Console.WriteLine($"10 / 0 = {divide.Result}");
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi gRPC: {ex.StatusCode}");
    Console.WriteLine($"Thong bao: {ex.Status.Detail}");
}

Console.WriteLine("\n===== 3. KIEM TRA DEADLINE =====");
try
{
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode}");
    Console.WriteLine($"Thong bao: {ex.Status.Detail}");
}

Console.WriteLine("\n===== 4. KIEM TRA CANCELLATION =====");
using var cts = new CancellationTokenSource();
cts.Cancel();
try
{
    await client.AddAsync(
        new CalcRequest { A = 3, B = 4 },
        cancellationToken: cts.Token);
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode}");
}

Console.WriteLine("\n===== 5. SERVER STREAMING: BANG CUU CHUONG 5 =====");
try
{
    using var table = client.MultiplicationTable(new TableRequest { Number = 5 });
    await foreach (var row in table.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"5 x {row.Multiplier} = {row.Result}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi stream: {ex.StatusCode} - {ex.Status.Detail}");
}
