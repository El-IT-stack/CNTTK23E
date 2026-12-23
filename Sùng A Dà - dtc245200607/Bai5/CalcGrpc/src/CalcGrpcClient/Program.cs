using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Connected to Calculator gRPC service at {serverUrl}");

var add = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {add.Result}");

var subtract = await client.SubtractAsync(new CalcRequest { A = 10, B = 3 });
Console.WriteLine($"Subtract(10, 3) = {subtract.Result}");

var multiply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {multiply.Result}");

var divide = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
Console.WriteLine($"Divide(100, 4) = {divide.Result}");

try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex)
{
    Console.WriteLine($"Divide(10, 0) failed: {ex.StatusCode} - {ex.Status.Detail}");
}

Console.WriteLine("Multiplication table for 7:");
using (var tableCall = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 100 }))
{
    await foreach (var row in tableCall.ResponseStream.ReadAllAsync())
    {
        Console.WriteLine($"  {row.Line}");
    }
}

try
{
    // An already-expired deadline demonstrates the client-side deadline status deterministically.
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Deadline example: {ex.StatusCode}");
}

using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    try
    {
        await client.AddAsync(
            new CalcRequest { A = 3, B = 4 },
            cancellationToken: cancelled.Token);
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
    {
        Console.WriteLine($"Cancellation example: {ex.StatusCode}");
    }
}

var sqrt = await client.SqrtAsync(new SqrtRequest { Value = 81 });
Console.WriteLine($"Sqrt(81) = {sqrt.Result}");

try
{
    await client.SqrtAsync(new SqrtRequest { Value = -1 });
}
catch (RpcException ex)
{
    Console.WriteLine($"Sqrt(-1) failed: {ex.StatusCode} - {ex.Status.Detail}");
}

Console.WriteLine("Countdown from 5 with a 1.6-second deadline:");
using (var countdown = client.Countdown(
           new CountdownRequest { From = 5 },
           deadline: DateTime.UtcNow.AddMilliseconds(1600)))
{
    try
    {
        await foreach (var tick in countdown.ResponseStream.ReadAllAsync())
        {
            Console.WriteLine($"  {tick.Value}");
        }
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
    {
        Console.WriteLine($"Countdown stopped: {ex.StatusCode}");
    }
}
