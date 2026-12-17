
using CalcGrpc;
using Grpc.Core;

namespace CalcGrpcService.Services;

public class CalculatorService : Calculator.CalculatorBase
{
    public override Task<CalcReply> Add(
        CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply
        {
            Result = request.A + request.B
        });

    public override Task<CalcReply> Subtract(
        CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply
        {
            Result = request.A - request.B
        });

    public override Task<CalcReply> Multiply(
        CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply
        {
            Result = request.A * request.B
        });

    public override Task<CalcReply> Divide(
        CalcRequest request, ServerCallContext context)
    {
        if (request.B == 0)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Khong the chia cho 0."));
        }

        return Task.FromResult(new CalcReply
        {
            Result = request.A / request.B
        });
    }
    public override async Task MultiplicationTable(
    TableRequest request,
    IServerStreamWriter<TableRow> responseStream,
    ServerCallContext context)
{
    for (var i = 1; i <= 10; i++)
    {
        await responseStream.WriteAsync(new TableRow
        {
            Step = i,
            Line = $"{request.Number} x {i} = {request.Number * i}"
        });

        Console.WriteLine($"[Server] da gui dong {i}");

        await Task.Delay(
            request.DelayMs,
            context.CancellationToken);
    }
}
public override Task<CalcReply> Sqrt(
    SqrtRequest r,
    ServerCallContext c)
{
    if (r.Value < 0)
    {
        throw new RpcException(
            new Status(
                StatusCode.InvalidArgument,
                "So am khong co can bac hai."));
    }

    return Task.FromResult(
        new CalcReply
        {
            Result = Math.Sqrt(r.Value)
        });
}
public override async Task Countdown(
    CountdownRequest request,
    IServerStreamWriter<CountdownTick> responseStream,
    ServerCallContext context)
{
    for (var i = request.From; i >= 0; i--)
    {
        await responseStream.WriteAsync(
            new CountdownTick { Value = i });

        Console.WriteLine($"[Server] Da gui: {i}");

        await Task.Delay(1000, context.CancellationToken);
    }
}
}