using CalcGrpc;
using Grpc.Core;

namespace CalcGrpcService.Services;

public sealed class CalculatorService : Calculator.CalculatorBase
{
    public override Task<CalcReply> Add(CalcRequest request, ServerCallContext context) =>
        Task.FromResult(new CalcReply { Result = request.A + request.B });

    public override Task<CalcReply> Subtract(CalcRequest request, ServerCallContext context) =>
        Task.FromResult(new CalcReply { Result = request.A - request.B });

    public override Task<CalcReply> Multiply(CalcRequest request, ServerCallContext context) =>
        Task.FromResult(new CalcReply { Result = request.A * request.B });

    public override Task<CalcReply> Divide(CalcRequest request, ServerCallContext context)
    {
        if (request.B == 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Khong the chia cho 0."));
        }

        return Task.FromResult(new CalcReply { Result = request.A / request.B });
    }

    public override Task<CalcReply> Sqrt(SqrtRequest request, ServerCallContext context)
    {
        if (request.Value < 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "So am khong co can bac hai."));
        }

        return Task.FromResult(new CalcReply { Result = Math.Sqrt(request.Value) });
    }

    public override async Task Countdown(
        CountdownRequest request,
        IServerStreamWriter<CountdownTick> responseStream,
        ServerCallContext context)
    {
        if (request.From < 1 || request.From > 100)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Gia tri dem phai tu 1 den 100."));
        }

        for (var value = request.From; value >= 1; value--)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            await responseStream.WriteAsync(new CountdownTick { Value = value });
            if (value > 1)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), context.CancellationToken);
            }
        }
    }

    public override async Task MultiplicationTable(
        TableRequest request,
        IServerStreamWriter<TableRow> responseStream,
        ServerCallContext context)
    {
        if (request.Number < 1 || request.Number > 9)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "So phai tu 1 den 9."));
        }

        var delayMs = Math.Clamp(request.DelayMs, 0, 5000);
        for (var step = 1; step <= 10; step++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            await responseStream.WriteAsync(new TableRow
            {
                Step = step,
                Line = $"{request.Number} x {step} = {request.Number * step}"
            });

            if (delayMs > 0 && step < 10)
            {
                await Task.Delay(delayMs, context.CancellationToken);
            }
        }
    }
}
