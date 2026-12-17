using CalcGrpc;
using Grpc.Core;

namespace CalcGrpcService.Services;

public sealed class CalculatorService : Calculator.CalculatorBase
{
    private readonly ILogger<CalculatorService> _logger;

    public CalculatorService(ILogger<CalculatorService> logger)
    {
        _logger = logger;
    }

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
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Khong the chia cho 0."));
        }

        return Task.FromResult(new CalcReply { Result = request.A / request.B });
    }

    public override Task<CalcReply> Sqrt(SqrtRequest request, ServerCallContext context)
    {
        if (request.Value < 0)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "So am khong co can bac hai."));
        }

        return Task.FromResult(new CalcReply { Result = Math.Sqrt(request.Value) });
    }

    public override async Task MultiplicationTable(
        TableRequest request,
        IServerStreamWriter<TableRow> responseStream,
        ServerCallContext context)
    {
        if (request.Number is < 1 or > 9)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "So phai tu 1 den 9."));
        }

        if (request.DelayMs < 0)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Delay khong duoc am."));
        }

        for (var i = 1; i <= 10; i++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            var row = new TableRow
            {
                Step = i,
                Line = $"{request.Number} x {i} = {request.Number * i}"
            };

            await responseStream.WriteAsync(row, context.CancellationToken);
            _logger.LogInformation(
                "[Server] da gui dong {Step}: {Line}",
                row.Step,
                row.Line);

            if (i < 10 && request.DelayMs > 0)
            {
                await Task.Delay(request.DelayMs, context.CancellationToken);
            }
        }
    }
}
