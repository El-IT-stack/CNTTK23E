using CalcGrpcService;
using Grpc.Core;
using Grpc.Net.Client;

var address = args.Length > 0 ? args[0] : "http://localhost:5200";
using var channel = GrpcChannel.ForAddress(address);
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Ket noi toi {address}");
Console.WriteLine("=== 1. Unary RPCs ===");

var addReply = await client.AddAsync(new CalcRequest { A = 12, B = 5 });
Console.WriteLine($"Add(12, 5) = {addReply.Result}");

var subReply = await client.SubtractAsync(new CalcRequest { A = 12, B = 5 });
Console.WriteLine($"Subtract(12, 5) = {subReply.Result}");

var mulReply = await client.MultiplyAsync(new CalcRequest { A = 12, B = 5 });
Console.WriteLine($"Multiply(12, 5) = {mulReply.Result}");

var divReply = await client.DivideAsync(new CalcRequest { A = 12, B = 5 });
Console.WriteLine($"Divide(12, 5) = {divReply.Result}");

Console.WriteLine("\n=== 2. Kiem thu RpcException ===");

// Case 1: Chia cho 0 -> InvalidArgument
try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex)
{
    Console.WriteLine($"[Chia cho 0] StatusCode={ex.StatusCode}, Detail={ex.Status.Detail}");
}

// Case 2: Deadline qua khu -> DeadlineExceeded
try
{
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddSeconds(-1));
}
catch (RpcException ex)
{
    Console.WriteLine($"[Deadline qua khu] StatusCode={ex.StatusCode}, Detail={ex.Status.Detail}");
}

// Case 3: Huy bang CancellationTokenSource -> Cancelled
try
{
    using var cts = new CancellationTokenSource();
    cts.Cancel();
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        cancellationToken: cts.Token);
}
catch (RpcException ex)
{
    Console.WriteLine($"[CancellationToken] StatusCode={ex.StatusCode}, Detail={ex.Status.Detail}");
}

Console.WriteLine("\n=== 3. Server Streaming: Bang cuu chuong 7 (delay 200ms) ===");
using (var streamCall = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 }))
{
    await foreach (var row in streamCall.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine(row.Text);
    }
}

Console.WriteLine("\n=== 4. Server Streaming: Bang cuu chuong 9 (delay 200ms, deadline 700ms) ===");
try
{
    using var deadlineCall = client.MultiplicationTable(
        new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));

    await foreach (var row in deadlineCall.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine(row.Text);
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"[Ngat luong] StatusCode={ex.StatusCode}, Detail={ex.Status.Detail}");
}
