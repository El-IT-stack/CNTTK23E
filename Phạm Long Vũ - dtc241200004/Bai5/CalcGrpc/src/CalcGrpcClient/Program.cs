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
// 1. Mã lỗi từ server (chia cho 0 -> InvalidArgument)
try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex)
{
    Console.WriteLine($"Divide(10, 0) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// 2. Deadline đã quá hạn (-> DeadlineExceeded)
try
{
    await client.AddAsync(new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Add voi deadline qua khu -> Loi RPC: {ex.StatusCode}");
}

// 3. Hủy yêu cầu bằng CancellationToken (-> Cancelled)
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
// 1. Server streaming đủ 10 dòng (bảng 7)
Console.WriteLine("\nServer streaming: bang cuu chuong 7");
using var call = client.MultiplicationTable(
    new TableRequest { Number = 7, DelayMs = 200 });

await foreach (var row in call.ResponseStream.ReadAllAsync())
{
    Console.WriteLine($"nhan dong {row.Step,2}: {row.Line}");
}

// 2. Luồng có deadline 700 ms (bảng 9, mỗi dòng 200 ms -> cắt giữa chừng)
Console.WriteLine("\nLuồng co deadline 700 ms:");
try
{
    using var deadlineCall = client.MultiplicationTable(
        new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));

    await foreach (var row in deadlineCall.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"nhan dong {row.Step,2}: {row.Line}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"-> Loi RPC: {ex.StatusCode}");
}