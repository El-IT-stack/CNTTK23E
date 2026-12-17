using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.FirstOrDefault() ?? "http://localhost:5200";
using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);

await Show("Add(10, 20)", () => client.AddAsync(new CalcRequest { A = 10, B = 20 }, deadline: Deadline()));
await Show("Subtract(10, 3)", () => client.SubtractAsync(new CalcRequest { A = 10, B = 3 }, deadline: Deadline()));
await Show("Multiply(7, 8)", () => client.MultiplyAsync(new CalcRequest { A = 7, B = 8 }, deadline: Deadline()));
await Show("Divide(100, 4)", () => client.DivideAsync(new CalcRequest { A = 100, B = 4 }, deadline: Deadline()));
await Show("Divide(10, 0)", () => client.DivideAsync(new CalcRequest { A = 10 }, deadline: Deadline()));
await Show("Add voi deadline qua khu", () => client.AddAsync(new CalcRequest { A = 1, B = 2 },
    deadline: DateTime.UtcNow.AddMilliseconds(-1)));

using var canceled = new CancellationTokenSource();
canceled.Cancel();
await Show("Add bi huy", () => client.AddAsync(new CalcRequest { A = 3, B = 4 },
    deadline: Deadline(), cancellationToken: canceled.Token));

await Show("Sqrt(16)", () => client.SqrtAsync(new SqrtRequest { Value = 16 }, deadline: Deadline()));
await Show("Sqrt(-4)", () => client.SqrtAsync(new SqrtRequest { Value = -4 }, deadline: Deadline()));
await ShowStream("Bang cuu chuong 7", () => client.MultiplicationTable(
    new TableRequest { Number = 7, DelayMs = 200 }, deadline: Deadline()), row => row.Line);
await ShowStream("Bang cuu chuong 9 (700 ms)", () => client.MultiplicationTable(
    new TableRequest { Number = 9, DelayMs = 200 }, deadline: DateTime.UtcNow.AddMilliseconds(700)), row => row.Line);
await ShowStream("Bang cuu chuong 10", () => client.MultiplicationTable(
    new TableRequest { Number = 10 }, deadline: Deadline()), row => row.Line);
await ShowStream("Countdown(5) (2.5 giay)", () => client.Countdown(
    new CountdownRequest { From = 5 }, deadline: DateTime.UtcNow.AddMilliseconds(2500)), tick => tick.Value.ToString());

static DateTime Deadline() => DateTime.UtcNow.AddSeconds(3);

static async Task Show(string label, Func<AsyncUnaryCall<CalcReply>> invoke)
{
    try
    {
        using var call = invoke();
        Console.WriteLine($"{label} = {(await call).Result}");
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"{label} -> {ex.StatusCode}: {ex.Status.Detail}");
    }
}

static async Task ShowStream<T>(string label, Func<AsyncServerStreamingCall<T>> invoke, Func<T, string> format)
{
    Console.WriteLine(label);
    var received = 0;
    try
    {
        using var call = invoke();
        await foreach (var item in call.ResponseStream.ReadAllAsync())
            Console.WriteLine($"  {++received}: {format(item)}");
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"  {ex.StatusCode} sau {received} dong: {ex.Status.Detail}");
    }
}
