using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;
var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
// 1. kênh tới máy chủ
using var channel = GrpcChannel.ForAddress(serverUrl);
// 2. client SINH từ .proto
var client = new Calculator.CalculatorClient(channel);
// 3. gọi như gọi hàm
var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {addReply.Result}");
var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");
// 1. Bắt mã lỗi nghiệp vụ từ Server (ví dụ: chia cho 0 -> InvalidArgument)
try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// 2. Đặt Deadline (hạn chót) cho lời gọi -> quá hạn báo DeadlineExceeded
try
{
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode}");
}

// 3. Hủy yêu cầu giữa chừng bằng CancellationToken -> báo Cancelled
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
    Console.WriteLine($"Loi RPC: {ex.StatusCode}");
}
// 4. Server streaming: nhận từng dòng bảng cửu chương
Console.WriteLine("\nServer streaming: bang cuu chuong 7");
using var call = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 });

await foreach (var row in call.ResponseStream.ReadAllAsync())
{
    Console.WriteLine($"nhan dong {row.Step}: {row.Line}");
}

// (Tùy chọn) Thử Server streaming có đặt deadline ngắn (700ms) để thấy luồng bị cắt giữa chừng
Console.WriteLine("\nLuong co deadline 700 ms, moi dong 200 ms:");
try
{
    using var streamDeadlineCall = client.MultiplicationTable(
        new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));

    await foreach (var row in streamDeadlineCall.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"nhan dong {row.Step}: {row.Line}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"-> Loi RPC: {ex.StatusCode} sau khi nhan mot phan luong");
}
// --- KIỂM TRA PHẦN LUYỆN TẬP: Sqrt & Countdown ---
Console.WriteLine("\n--- Luyen tap: Sqrt ---");
var sqrtReply = await client.SqrtAsync(new SqrtRequest { Value = 16 });
Console.WriteLine($"Sqrt(16) = {sqrtReply.Result}");

try
{
    await client.SqrtAsync(new SqrtRequest { Value = -4 });
}
catch (RpcException ex)
{
    Console.WriteLine($"Sqrt(-4) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

Console.WriteLine("\n--- Luyen tap: Countdown(5) voi deadline 2.5s ---");
try
{
    using var countdownCall = client.Countdown(
        new CountdownRequest { From = 5 },
        deadline: DateTime.UtcNow.AddSeconds(2.5));

    await foreach (var tick in countdownCall.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"Countdown nhan: {tick.Value}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"-> Loi RPC: {ex.StatusCode} (het han 2.5s)");
}