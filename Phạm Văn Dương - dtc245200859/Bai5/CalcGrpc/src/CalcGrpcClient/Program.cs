using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.");

var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {addReply.Result}");

var subtractReply = await client.SubtractAsync(new CalcRequest { A = 10, B = 3 });
Console.WriteLine($"Subtract(10, 3) = {subtractReply.Result}");

var multiplyReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {multiplyReply.Result}");

var divideReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
Console.WriteLine($"Divide(100, 4) = {divideReply.Result}");

try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
}
catch (RpcException exception)
{
    Console.WriteLine($"Divide(10, 0) -> Loi RPC: {exception.StatusCode} - {exception.Status.Detail}");
}

try
{
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException exception) when (exception.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine("Add voi deadline qua khu -> Loi RPC: DeadlineExceeded");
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
    catch (RpcException exception) when (exception.StatusCode == StatusCode.Cancelled)
    {
        Console.WriteLine("Add bi huy -> Loi RPC: Cancelled");
    }
}

Console.WriteLine("Server streaming: bang cuu chuong 7");
using var tableCall = client.MultiplicationTable(
    new TableRequest { Number = 7, DelayMs = 200 },
    deadline: DateTime.UtcNow.AddSeconds(3));

await foreach (var row in tableCall.ResponseStream.ReadAllAsync())
{
    Console.WriteLine($"nhan dong {row.Step}: {row.Line}");
}
