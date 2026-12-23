using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);

var add = await client.AddAsync(new CalcRequest { A = 10, B = 20 }, deadline: Soon());
Console.WriteLine($"Add(10, 20) = {add.Result}");
var subtract = await client.SubtractAsync(new CalcRequest { A = 10, B = 3 }, deadline: Soon());
Console.WriteLine($"Subtract(10, 3) = {subtract.Result}");
var multiply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 }, deadline: Soon());
Console.WriteLine($"Multiply(7, 8) = {multiply.Result}");
var divide = await client.DivideAsync(new CalcRequest { A = 100, B = 4 }, deadline: Soon());
Console.WriteLine($"Divide(100, 4) = {divide.Result}");

await ShowErrorAsync("Divide(10, 0)", StatusCode.InvalidArgument,
    async () => await client.DivideAsync(new CalcRequest { A = 10, B = 0 }, deadline: Soon()));
await ShowErrorAsync("Add voi deadline qua khu", StatusCode.DeadlineExceeded,
    async () => await client.AddAsync(new CalcRequest { A = 1, B = 2 }, deadline: DateTime.UtcNow.AddMilliseconds(-1)));

using var cancellation = new CancellationTokenSource();
cancellation.Cancel();
await ShowErrorAsync("Add bi huy", StatusCode.Cancelled,
    async () => await client.AddAsync(new CalcRequest { A = 3, B = 4 },
        deadline: Soon(), cancellationToken: cancellation.Token));

Console.WriteLine("Server streaming: bang cuu chuong 7");
using (var call = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 }, deadline: Soon()))
{
    await foreach (var row in call.ResponseStream.ReadAllAsync())
        Console.WriteLine($"nhan dong {row.Step,2}: {row.Line}");
}

var received = 0;
try
{
    using var call = client.MultiplicationTable(new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));
    await foreach (var row in call.ResponseStream.ReadAllAsync())
    {
        received++;
        Console.WriteLine($"nhan dong {row.Step,2}: {row.Line}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Bang 9 -> {ex.StatusCode} sau {received} dong");
}

var root = await client.SqrtAsync(new SqrtRequest { Value = 16 }, deadline: Soon());
Console.WriteLine($"Sqrt(16) = {root.Result}");
await ShowErrorAsync("Sqrt(-4)", StatusCode.InvalidArgument,
    async () => await client.SqrtAsync(new SqrtRequest { Value = -4 }, deadline: Soon()));
await ShowErrorAsync("Bang 10", StatusCode.InvalidArgument, async () =>
{
    using var call = client.MultiplicationTable(new TableRequest { Number = 10 }, deadline: Soon());
    await call.ResponseStream.MoveNext();
});
await ShowErrorAsync("Countdown(5)", StatusCode.DeadlineExceeded, async () =>
{
    using var call = client.Countdown(new CountdownRequest { From = 5 },
        deadline: DateTime.UtcNow.AddSeconds(2.5));
    await foreach (var tick in call.ResponseStream.ReadAllAsync())
        Console.WriteLine($"Countdown: {tick.Value}");
});

static DateTime Soon() => DateTime.UtcNow.AddSeconds(3);

static async Task ShowErrorAsync(string label, StatusCode expected, Func<Task> call)
{
    try
    {
        await call();
    }
    catch (RpcException ex) when (ex.StatusCode == expected)
    {
        Console.WriteLine($"{label} -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
        return;
    }

    throw new InvalidOperationException($"{label}: khong nhan duoc {expected}.");
}
