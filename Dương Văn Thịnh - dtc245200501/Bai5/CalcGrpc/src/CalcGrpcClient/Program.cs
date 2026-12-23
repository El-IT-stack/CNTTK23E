using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var command = args.ElementAtOrDefault(0)?.ToLowerInvariant();
var isExampleCommand = command is "sqrt" or "countdown";
var serverAddress = isExampleCommand
    ? args.Skip(1).FirstOrDefault(value => Uri.TryCreate(value, UriKind.Absolute, out _)) ?? "https://localhost:7009"
    : args.ElementAtOrDefault(0) ?? "https://localhost:7009";

using var channel = GrpcChannel.ForAddress(serverAddress);
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Connected to calculator at {serverAddress}");

if (command == "sqrt")
{
    var valueText = args.ElementAtOrDefault(1) is { } firstArg && Uri.TryCreate(firstArg, UriKind.Absolute, out _)
        ? args.ElementAtOrDefault(2)
        : args.ElementAtOrDefault(1);
    if (!double.TryParse(valueText, out var value))
    {
        Console.Write("Number to square root: ");
        if (!double.TryParse(Console.ReadLine(), out value))
        {
            Console.WriteLine("Please enter a valid number.");
            return;
        }
    }

    try
    {
        var reply = await client.SqrtAsync(new SqrtRequest { Value = value });
        Console.WriteLine($"Square root: {reply.Result}");
    }
    catch (RpcException exception)
    {
        Console.WriteLine($"Calculation failed: {exception.Status.Detail}");
    }
    return;
}

if (command == "countdown")
{
    var fromText = args.ElementAtOrDefault(1) is { } secondArg && Uri.TryCreate(secondArg, UriKind.Absolute, out _)
        ? args.ElementAtOrDefault(2)
        : args.ElementAtOrDefault(1);
    if (!int.TryParse(fromText, out var from) || from < 0)
    {
        Console.Write("Countdown from (zero or positive): ");
        if (!int.TryParse(Console.ReadLine(), out from) || from < 0)
        {
            Console.WriteLine("Please enter a non-negative whole number.");
            return;
        }
    }

    var deadlineIndex = Uri.TryCreate(args.ElementAtOrDefault(1), UriKind.Absolute, out _) ? 3 : 2;
    var deadlineMs = int.TryParse(args.ElementAtOrDefault(deadlineIndex), out var parsedDeadline) ? parsedDeadline : 2500;
    try
    {
        using var call = client.Countdown(new CountdownRequest { From = from }, deadline: DateTime.UtcNow.AddMilliseconds(deadlineMs));
        await foreach (var tick in call.ResponseStream.ReadAllAsync())
        {
            Console.WriteLine(tick.Value);
        }
    }
    catch (RpcException exception)
    {
        Console.WriteLine($"Countdown stopped: {exception.StatusCode} - {exception.Status.Detail}");
    }
    return;
}

if (command == "help")
{
    Console.WriteLine("Usage: CalcGrpcClient [serverUrl] | sqrt <number> [serverUrl] | countdown <n> [serverUrl] [deadlineMs]");
    return;
}

while (true)
{
    Console.Write("First number (or q to quit): ");
    var firstText = Console.ReadLine();
    if (string.Equals(firstText, "q", StringComparison.OrdinalIgnoreCase))
    {
        break;
    }

    if (!double.TryParse(firstText, out var first))
    {
        Console.WriteLine("Please enter a valid number.");
        continue;
    }

    Console.Write("Operation (+, -, *, /): ");
    var operation = Console.ReadLine();
    Console.Write("Second number: ");
    if (!double.TryParse(Console.ReadLine(), out var second))
    {
        Console.WriteLine("Please enter a valid number.");
        continue;
    }

    var request = new CalculationRequest
    {
        FirstNumber = first,
        SecondNumber = second
    };

    try
    {
        var reply = operation switch
        {
            "+" => await client.AddAsync(request),
            "-" => await client.SubtractAsync(request),
            "*" => await client.MultiplyAsync(request),
            "/" => await client.DivideAsync(request),
            _ => null
        };

        if (reply is null)
        {
            Console.WriteLine("Unknown operation. Choose +, -, *, or /.");
            continue;
        }

        Console.WriteLine($"Result: {reply.Result}");
    }
    catch (RpcException exception)
    {
        Console.WriteLine($"Calculation failed: {exception.Status.Detail}");
    }
}
