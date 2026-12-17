
using CalcGrpc;
using Grpc.Net.Client;
using Grpc.Core;

var serverUrl = args.Length > 0
    ? args[0]
    : "http://localhost:5200";

// 1. Tạo kênh kết nối tới máy chủ
using var channel = GrpcChannel.ForAddress(serverUrl);

// 2. Tạo client từ file .proto
var client = new Calculator.CalculatorClient(channel);

// 3. Gọi các thủ tục gRPC

var addReply = await client.AddAsync(
    new CalcRequest { A = 10, B = 20 });

Console.WriteLine($"Add(10, 20) = {addReply.Result}");

var mulReply = await client.MultiplyAsync(
    new CalcRequest { A = 7, B = 8 });

Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");


// Kiểm tra chia cho 0
try
{
    await client.DivideAsync(
        new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex)
{
    Console.WriteLine(
        $"Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// Kiểm tra Deadline đã hết hạn
try
{
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException ex) when (
    ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine("Add voi deadline qua khu -> Loi RPC: DeadlineExceeded");
}

// Kiểm tra hủy yêu cầu
using var cts = new CancellationTokenSource();
cts.Cancel();

try
{
    await client.AddAsync(
        new CalcRequest { A = 3, B = 4 },
        cancellationToken: cts.Token);
}
catch (RpcException ex) when (
    ex.StatusCode == StatusCode.Cancelled)
{
    Console.WriteLine("Add bi huy -> Loi RPC: Cancelled");
}
// Server Streaming: nhan bang cuu chuong 7
using var call = client.MultiplicationTable(
    new TableRequest { Number = 7, DelayMs = 200 });

await foreach (var row in call.ResponseStream.ReadAllAsync())
{
    Console.WriteLine(row.Line);
}
// Kiem tra Sqrt(16)
var sqrtReply = await client.SqrtAsync(
    new SqrtRequest { Value = 16 });

Console.WriteLine($"Sqrt(16) = {sqrtReply.Result}");

// Kiem tra Sqrt(-4)
try
{
    await client.SqrtAsync(
        new SqrtRequest { Value = -4 });
}
catch (RpcException ex)
{
    Console.WriteLine(
        $"Sqrt(-4) -> {ex.StatusCode}: {ex.Status.Detail}");
}
// Server Streaming: Countdown voi deadline 2.5 giay
using var countdownCall = client.Countdown(
    new CountdownRequest { From = 5 },
    deadline: DateTime.UtcNow.AddMilliseconds(2500));

try
{
    await foreach (var tick in countdownCall.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"Countdown: {tick.Value}");
    }
}
catch (RpcException ex) when (
    ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Countdown stopped: {ex.StatusCode}");
}
