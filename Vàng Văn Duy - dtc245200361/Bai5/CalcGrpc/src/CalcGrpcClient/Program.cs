using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.FirstOrDefault() ?? "http://localhost:5200";

using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);

var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {addReply.Result}");

var subtractReply = await client.SubtractAsync(new CalcRequest { A = 20, B = 10 });
Console.WriteLine($"Subtract(20, 10) = {subtractReply.Result}");

var multiplyReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {multiplyReply.Result}");

var divideReply = await client.DivideAsync(new CalcRequest { A = 20, B = 4 });
Console.WriteLine($"Divide(20, 4) = {divideReply.Result}");

try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"Divide(10, 0) -> RPC error: {ex.StatusCode} - {ex.Status.Detail}");
}

try
{
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Add with expired deadline -> RPC error: {ex.StatusCode}");
}

using (var cancellation = new CancellationTokenSource())
{
    cancellation.Cancel();
    try
    {
        await client.AddAsync(
            new CalcRequest { A = 3, B = 4 },
            cancellationToken: cancellation.Token);
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
    {
        Console.WriteLine($"Add with cancellation -> RPC error: {ex.StatusCode}");
    }
}

Console.WriteLine("Multiplication table for 7:");
using (var tableCall = client.MultiplicationTable(
           new TableRequest { Number = 7, DelayMs = 200 }))
{
    await foreach (var row in tableCall.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine(row.Line);
    }
}
