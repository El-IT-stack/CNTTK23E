using System.Text;
using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

Console.OutputEncoding = Encoding.UTF8;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";

using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.");

try
{
    // 1. Unary: 4 phep tinh co ban
    var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
    Console.WriteLine($"Add(10, 20) = {addReply.Result}");

    var subReply = await client.SubtractAsync(new CalcRequest { A = 10, B = 3 });
    Console.WriteLine($"Subtract(10, 3) = {subReply.Result}");

    var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
    Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");

    var divReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
    Console.WriteLine($"Divide(100, 4) = {divReply.Result}");

    // 2. Loi InvalidArgument: chia cho 0
    try
    {
        await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"Divide(10, 0) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
    }

    // 3. DeadlineExceeded: dat han qua khu
    try
    {
        await client.AddAsync(
            new CalcRequest { A = 1, B = 2 },
            deadline: DateTime.UtcNow.AddMilliseconds(-1));
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
    {
        Console.WriteLine($"Add voi deadline qua khu -> Loi RPC: {ex.StatusCode}");
    }

    // 4. CancellationToken: huy yeu cau
    using (var cts = new CancellationTokenSource())
    {
        cts.Cancel();
        try
        {
            await client.AddAsync(
                new CalcRequest { A = 3, B = 4 },
                cancellationToken: cts.Token);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
        {
            Console.WriteLine($"Add bi huy -> Loi RPC: {ex.StatusCode}");
        }
    }

    // 5. Server streaming: bang cuu chuong 7
    Console.WriteLine("\nServer streaming: bang cuu chuong 7");
    using (var call = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 }))
    {
        await foreach (var row in call.ResponseStream.ReadAllAsync())
        {
            Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");
        }
    }

    // 6. Server streaming co deadline 700ms cat giua chung (bang 9, moi dong 200ms)
    Console.WriteLine("\nLuong co deadline 700 ms, moi dong 200 ms (bang 9):");
    try
    {
        using var callDeadline = client.MultiplicationTable(
            new TableRequest { Number = 9, DelayMs = 200 },
            deadline: DateTime.UtcNow.AddMilliseconds(700));

        await foreach (var row in callDeadline.ResponseStream.ReadAllAsync())
        {
            Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");
        }
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
    {
        Console.WriteLine($"  -> Loi RPC: {ex.StatusCode} (cat giua chung khi het han)");
    }

    // 7. Kiem tra du lieu streaming: Number = 10 -> InvalidArgument
    try
    {
        using var callInvalid = client.MultiplicationTable(new TableRequest { Number = 10, DelayMs = 100 });
        await foreach (var _ in callInvalid.ResponseStream.ReadAllAsync()) { }
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
    {
        Console.WriteLine($"MultiplicationTable(10) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
    }

    // 8. Luyen tap Bai A: Sqrt(16) va Sqrt(-4)
    Console.WriteLine("\nLuyen tap Bai A: Sqrt");
    var sqrtOk = await client.SqrtAsync(new SqrtRequest { Value = 16 });
    Console.WriteLine($"Sqrt(16) = {sqrtOk.Result}");
    try
    {
        await client.SqrtAsync(new SqrtRequest { Value = -4 });
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"Sqrt(-4) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
    }

    // 9. Luyen tap Bai B: Countdown(5) voi deadline 2.5s -> nhan 5, 4, 3 roi DeadlineExceeded
    Console.WriteLine("\nLuyen tap Bai B: Countdown(5) voi deadline 2.5 giay:");
    try
    {
        using var callCountdown = client.Countdown(
            new CountdownRequest { From = 5 },
            deadline: DateTime.UtcNow.AddSeconds(2.5));

        await foreach (var tick in callCountdown.ResponseStream.ReadAllAsync())
        {
            Console.WriteLine($"  Countdown tick: {tick.Value}");
        }
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
    {
        Console.WriteLine($"  -> Loi RPC: {ex.StatusCode}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi ket noi gRPC: {ex.StatusCode} - {ex.Status.Detail}");
}
