using CalcGrpc;
using Grpc.Core;

namespace CalcGrpcService.Services;

public sealed class CalculatorService(ILogger<CalculatorService> logger) : Calculator.CalculatorBase
{
    public override Task<CalcReply> Add(CalcRequest request, ServerCallContext context)
        => Result(request.A + request.B);

    public override Task<CalcReply> Subtract(CalcRequest request, ServerCallContext context)
        => Result(request.A - request.B);

    public override Task<CalcReply> Multiply(CalcRequest request, ServerCallContext context)
        => Result(request.A * request.B);

    public override Task<CalcReply> Divide(CalcRequest request, ServerCallContext context)
    {
        if (request.B == 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Khong the chia cho 0."));

        return Result(request.A / request.B);
    }

    public override Task<CalcReply> Sqrt(SqrtRequest request, ServerCallContext context)
    {
        if (request.Value < 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "So am khong co can bac hai."));

        return Result(Math.Sqrt(request.Value));
    }

    public override async Task MultiplicationTable(TableRequest request,
        IServerStreamWriter<TableRow> responseStream, ServerCallContext context)
    {
        if (request.Number is < 1 or > 9)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "So phai tu 1 den 9."));
        if (request.DelayMs < 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "DelayMs phai tu 0 tro len."));

        for (var step = 1; step <= 10; step++)
        {
            if (step > 1)
                await Task.Delay(request.DelayMs, context.CancellationToken);

            await responseStream.WriteAsync(new TableRow
            {
                Step = step,
                Line = $"{request.Number} x {step} = {request.Number * step}"
            }, context.CancellationToken);
            logger.LogInformation("Da gui dong {Step} cua bang {Number}", step, request.Number);
        }
    }

    public override async Task Countdown(CountdownRequest request,
        IServerStreamWriter<CountdownTick> responseStream, ServerCallContext context)
    {
        if (request.From < 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "So bat dau phai tu 0 tro len."));

        for (var value = request.From; value >= 0; value--)
        {
            if (value < request.From)
                await Task.Delay(TimeSpan.FromSeconds(1), context.CancellationToken);

            await responseStream.WriteAsync(new CountdownTick { Value = value }, context.CancellationToken);
        }
    }

    private static Task<CalcReply> Result(double value)
        => Task.FromResult(new CalcReply { Result = value });
}
