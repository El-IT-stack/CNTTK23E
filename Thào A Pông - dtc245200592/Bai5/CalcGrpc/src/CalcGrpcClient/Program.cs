using Grpc.Net.Client;
using CalcGrpc;

using var channel = GrpcChannel.ForAddress(
    args.Length > 0 ? args[0] : "http://localhost:5240");

var client = new Calculator.CalculatorClient(channel);

Console.Write("Nhap so a: ");
int a = int.Parse(Console.ReadLine()!);

Console.Write("Nhap so b: ");
int b = int.Parse(Console.ReadLine()!);

var result = await client.AddAsync(new CalcRequest
{
    A = a,
    B = b
});

Console.WriteLine($"Ket qua: {a} + {b} = {result.Result}");
