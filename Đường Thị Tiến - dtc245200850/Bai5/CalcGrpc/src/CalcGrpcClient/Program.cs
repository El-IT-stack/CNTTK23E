using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";

// 1. Kênh tới máy chủ
using var channel = GrpcChannel.ForAddress(serverUrl);
// 2. Client sinh từ .proto
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.");

// --- BƯỚC 6: Gọi thủ tục Unary ---
var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {addReply.Result}");
var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");
var subReply = await client.SubtractAsync(new CalcRequest { A = 20, B = 8 });
Console.WriteLine($"Subtract(20, 8) = {subReply.Result}");
var divReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
Console.WriteLine($"Divide(100, 4) = {divReply.Result}");

// --- BƯỚC 7: Ba cơ chế chống "treo" ---
// 1. Mã lỗi (InvalidArgument khi chia cho 0)
try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex)
{
    Console.WriteLine($"Divide(10, 0) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// 2. Deadline (đặt hạn chót trong quá khứ để test quá hạn)
try
{
    await client.AddAsync(new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Add voi deadline qua khu -> Loi RPC: {ex.StatusCode}");
}

// 3. Hủy yêu cầu (CancellationToken)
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
// --- BƯỚC 8: Server streaming ---
Console.WriteLine("\nServer streaming: bang cuu chuong 7");
using var call = client.MultiplicationTable(
    new TableRequest { Number = 7, DelayMs = 200 });
await foreach (var row in call.ResponseStream.ReadAllAsync())
    Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");

// Test cắt luồng streaming bảng 9 với deadline 700ms (mỗi dòng 200ms)
Console.WriteLine("\nLuong co deadline 700 ms, moi dong 200 ms (bang 9):");
int receivedCount = 0;
try
{
    using var streamDeadlineCall = client.MultiplicationTable(
        new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));

    await foreach (var row in streamDeadlineCall.ResponseStream.ReadAllAsync())
    {
        receivedCount++;
        Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"  -> Loi RPC: {ex.StatusCode} sau {receivedCount} dong");
}