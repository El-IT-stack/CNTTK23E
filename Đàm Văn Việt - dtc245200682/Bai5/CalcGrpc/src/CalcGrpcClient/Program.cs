using CalcGrpc;
using CalcGrpc.WireExperiments;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.FirstOrDefault(a => a.StartsWith("http")) ?? "http://localhost:5200";
using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);
var passed = 0;
DateTime Deadline() => DateTime.UtcNow.AddSeconds(5);
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine($"PASS {++passed}: {message}");
}
async Task Error(Func<Task> action, StatusCode expected, string label)
{
    try { await action(); }
    catch (RpcException ex)
    {
        Check(ex.StatusCode == expected, $"{label}: {ex.StatusCode} - {ex.Status.Detail}");
        return;
    }
    throw new InvalidOperationException($"{label}: khong co loi {expected}");
}

try
{
    Console.WriteLine($"CalcGrpc -> {serverUrl}");
    if (args.Contains("--expect-unavailable"))
    {
        await Error(async () => await client.AddAsync(new CalcRequest { A = 1, B = 2 }, deadline: Deadline()),
            StatusCode.Unavailable, "May chu tat");
        return 0;
    }

    Check((await client.AddAsync(new CalcRequest { A = 10, B = 20 }, deadline: Deadline())).Result == 30, "Add(10,20) = 30");
    Check((await client.SubtractAsync(new CalcRequest { A = 10, B = 3 }, deadline: Deadline())).Result == 7, "Subtract(10,3) = 7");
    Check((await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 }, deadline: Deadline())).Result == 56, "Multiply(7,8) = 56");
    Check((await client.DivideAsync(new CalcRequest { A = 100, B = 4 }, deadline: Deadline())).Result == 25, "Divide(100,4) = 25");
    await Error(async () => await client.DivideAsync(new CalcRequest { A = 10, B = 0 }, deadline: Deadline()),
        StatusCode.InvalidArgument, "Chia cho 0");
    Check((await client.SqrtAsync(new SqrtRequest { Value = 16 }, deadline: Deadline())).Result == 4, "Sqrt(16) = 4");
    await Error(async () => await client.SqrtAsync(new SqrtRequest { Value = -4 }, deadline: Deadline()),
        StatusCode.InvalidArgument, "Sqrt(-4)");
    await Error(async () => await client.AddAsync(new CalcRequest { A = 1 }, deadline: DateTime.UtcNow.AddSeconds(-1)),
        StatusCode.DeadlineExceeded, "Deadline da qua");
    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        await Error(async () => await client.AddAsync(new CalcRequest { A = 1 }, cancellationToken: cancelled.Token),
            StatusCode.Cancelled, "Token da huy");
    }

    var rows = new List<TableRow>();
    using (var table = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 20 }, deadline: Deadline()))
        await foreach (var row in table.ResponseStream.ReadAllAsync())
        {
            rows.Add(row);
            Console.WriteLine($"Bang 7: {row.Line}");
        }
    Check(rows.Count == 10 && rows.Select(r => r.Step).SequenceEqual(Enumerable.Range(1, 10)) &&
        rows.All(r => r.Line == $"7 x {r.Step} = {7 * r.Step}"), "Streaming: du 10 dong, dung thu tu va gia tri");

    foreach (var request in new[] { new TableRequest { Number = 10 }, new TableRequest { Number = 7, DelayMs = -1 } })
        await Error(async () =>
        {
            using var call = client.MultiplicationTable(request, deadline: Deadline());
            await foreach (var row in call.ResponseStream.ReadAllAsync()) { }
        }, StatusCode.InvalidArgument, $"Bang sai Number={request.Number}, DelayMs={request.DelayMs}");

    var partial = new List<int>();
    await Error(async () =>
    {
        using var call = client.MultiplicationTable(new TableRequest { Number = 9, DelayMs = 200 },
            deadline: DateTime.UtcNow.AddMilliseconds(700));
        await foreach (var row in call.ResponseStream.ReadAllAsync()) partial.Add(row.Step);
    }, StatusCode.DeadlineExceeded, "Bang 9 deadline 700 ms");
    Check(partial.Count > 0 && partial.Count < 10, $"Bang 9 nhan {partial.Count} dong truoc deadline");

    var ticks = new List<int>();
    await Error(async () =>
    {
        using var call = client.Countdown(new CountdownRequest { From = 5 },
            deadline: DateTime.UtcNow.AddMilliseconds(2500));
        await foreach (var tick in call.ResponseStream.ReadAllAsync())
        {
            ticks.Add(tick.Value);
            Console.WriteLine($"Countdown: {tick.Value}");
        }
    }, StatusCode.DeadlineExceeded, "Countdown deadline 2,5 s");
    Check(ticks.Count > 0 && ticks.SequenceEqual(Enumerable.Range(0, ticks.Count).Select(i => 5 - i)) && ticks.Count < 6,
        $"Countdown nhan [{string.Join(",", ticks)}], dung thu tu, bi ngat giua luong");
    using (var cancellation = new CancellationTokenSource(100))
        await Error(async () =>
        {
            using var call = client.Countdown(new CountdownRequest { From = 5 }, cancellationToken: cancellation.Token);
            await foreach (var tick in call.ResponseStream.ReadAllAsync()) Console.WriteLine($"Truoc huy: {tick.Value}");
        }, StatusCode.Cancelled, "Countdown huy sau 100 ms");
    using (var call = client.Countdown(new CountdownRequest { From = 0 }, deadline: Deadline()))
    {
        var complete = new List<int>();
        await foreach (var tick in call.ResponseStream.ReadAllAsync()) complete.Add(tick.Value);
        Check(complete.SequenceEqual(new[] { 0 }), "Countdown(0) ket thuc binh thuong");
    }

    async Task<double> Wire<T>(string rpc, T request, MessageParser<T> parser) where T : class, IMessage<T>
    {
        var method = new Method<T, CalcReply>(MethodType.Unary, "calc.Calculator", rpc,
            Marshallers.Create<T>(x => x.ToByteArray(), bytes => parser.ParseFrom(bytes)),
            Marshallers.Create<CalcReply>(x => x.ToByteArray(), bytes => CalcReply.Parser.ParseFrom(bytes)));
        using var call = channel.CreateCallInvoker().AsyncUnaryCall(method, null, new CallOptions(deadline: Deadline()), request);
        return (await call.ResponseAsync).Result;
    }
    Check(await Wire("Subtract", new SwappedRequest { A = 10, B = 3 }, SwappedRequest.Parser) == -7,
        "Doi field number: Subtract(10,3) = -7");
    Check(Math.Abs(await Wire("Divide", new SwappedRequest { A = 100, B = 4 }, SwappedRequest.Parser) - 0.04) < 1e-12,
        "Doi field number: Divide(100,4) = 0.04");
    Check(await Wire("Subtract", new RenamedRequest { SoThuNhat = 10, B = 3 }, RenamedRequest.Parser) == 7,
        "Doi ten, giu field number: Subtract(10,3) = 7");

    Console.WriteLine($"CALC RESULT: {passed} checks passed.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"FAIL: {ex.Message}");
    return 1;
}
