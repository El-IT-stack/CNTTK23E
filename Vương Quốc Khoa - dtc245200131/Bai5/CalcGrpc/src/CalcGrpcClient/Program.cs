using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";

// 1. Tạo kênh tới máy chủ gRPC
using var channel = GrpcChannel.ForAddress(serverUrl);
// 2. Tạo client stub được sinh từ calculator.proto
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.");

try
{
    // ── BƯỚC 6: GỌI UNARY CƠ BẢN ─────────────────────────────────────────────
    var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
    Console.WriteLine($"Add(10, 20) = {addReply.Result}");

    var subReply = await client.SubtractAsync(new CalcRequest { A = 10, B = 3 });
    Console.WriteLine($"Subtract(10, 3) = {subReply.Result}");

    var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
    Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");

    var divReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
    Console.WriteLine($"Divide(100, 4) = {divReply.Result}");

    // ── BƯỚC 7: MÃ LỖI, DEADLINE, HỦY YÊU CẦU ───────────────────────────────
    try
    {
        await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"Divide(10, 0) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
    }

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

    // ── LUYỆN TẬP BÀI A: SQRT (UNARY) ────────────────────────────────────────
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

    // ── BƯỚC 8: SERVER STREAMING - BẢNG CỬU CHƯƠNG 7 ─────────────────────────
    Console.WriteLine("\nServer streaming: bang cuu chuong 7");
    using (var call = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 }))
    {
        await foreach (var row in call.ResponseStream.ReadAllAsync())
        {
            Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");
        }
    }

    // Kiểm tra tham số ngoài phạm vi 1..9 (Slide 41)
    try
    {
        using var badTable = client.MultiplicationTable(new TableRequest { Number = 10, DelayMs = 0 });
        await foreach (var _ in badTable.ResponseStream.ReadAllAsync()) { }
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"MultiplicationTable(10) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
    }

    // Luồng có deadline 700 ms, mỗi dòng 200 ms (Slide 40)
    Console.WriteLine("\nServer streaming voi deadline 700 ms (bang 9, moi dong 200 ms):");
    var countReceived = 0;
    try
    {
        using var callDeadline = client.MultiplicationTable(
            new TableRequest { Number = 9, DelayMs = 200 },
            deadline: DateTime.UtcNow.AddMilliseconds(700));
        await foreach (var row in callDeadline.ResponseStream.ReadAllAsync())
        {
            countReceived++;
            Console.WriteLine($"  nhan dong {row.Step,2}: {row.Line}");
        }
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
    {
        Console.WriteLine($"  -> Loi RPC: {ex.StatusCode} sau {countReceived} dong");
    }

    // ── LUYỆN TẬP BÀI B: COUNTDOWN(5) VỚI DEADLINE 2.5 GIÂY ─────────────────
    Console.WriteLine("\nLuyen tap Bai B: Countdown(5) voi deadline 2.5 s:");
    var ticks = new List<int>();
    try
    {
        using var cdCall = client.Countdown(
            new CountdownRequest { From = 5 },
            deadline: DateTime.UtcNow.AddMilliseconds(2500));
        await foreach (var tick in cdCall.ResponseStream.ReadAllAsync())
        {
            ticks.Add(tick.Value);
            Console.WriteLine($"  tick: {tick.Value}");
        }
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
    {
        Console.WriteLine($"  -> Loi RPC: {ex.StatusCode} sau {ticks.Count} phan tu ({string.Join(", ", ticks)})");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi ket noi gRPC: {ex.StatusCode} - {ex.Status.Detail}");
}
