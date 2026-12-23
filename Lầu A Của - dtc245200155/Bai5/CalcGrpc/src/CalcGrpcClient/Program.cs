
using Grpc.Net.Client;
using Grpc.Core;
using CalcGrpc;

// Ket noi den gRPC Server
using var channel = GrpcChannel.ForAddress("http://localhost:5200");

// Khoi tao Client
var client = new Calculator.CalculatorClient(channel);

// 1. Kiem tra loi chia cho 0
Console.WriteLine("===== KIEM TRA LOI CHIA CHO 0 =====");

try
{
    var divide = await client.DivideAsync(new CalcRequest
    {
        A = 10,
        B = 0
    });

    Console.WriteLine($"10 / 0 = {divide.Result}");
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi gRPC: {ex.StatusCode}");
    Console.WriteLine($"Thong bao: {ex.Status.Detail}");
}

// 2. Kiem tra Deadline
Console.WriteLine("\n===== KIEM TRA DEADLINE =====");

try
{
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1)
    );
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode}");
    Console.WriteLine($"Thong bao: {ex.Status.Detail}");
}


// 3. Kiem tra Cancellation
Console.WriteLine("\n===== KIEM TRA CANCELLATION =====");

using var cts = new CancellationTokenSource();
cts.Cancel();

try
{
    await client.AddAsync(
        new CalcRequest { A = 3, B = 4 },
        cancellationToken: cts.Token
    );
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode}");
}

// 3. Server Streaming: Bang cuu chuong
Console.WriteLine("\n===== BANG CUU CHUONG =====");

var table = client.MultiplicationTable(
    new TableRequest
    {
        Number = 5
    });

await foreach (var row in table.ResponseStream.ReadAllAsync())
{
    Console.WriteLine($"5 x {row.Multiplier} = {row.Result}");
}

Console.WriteLine("\nNhan Enter de ket thuc...");
Console.ReadLine();

