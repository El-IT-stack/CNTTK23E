using CalcGrpc;
using Grpc.Core;

namespace CalcGrpcService.Services;

public sealed class CalculatorService : Calculator.CalculatorBase
{
    public override Task<CalcReply> Add(CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply { Result = request.A + request.B });

    public override Task<CalcReply> Subtract(CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply { Result = request.A - request.B });

    public override Task<CalcReply> Multiply(CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply { Result = request.A * request.B });

    public override Task<CalcReply> Divide(CalcRequest request, ServerCallContext context)
    {
        if (request.B == 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Khong the chia cho 0."));
        }

        return Task.FromResult(new CalcReply { Result = request.A / request.B });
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

        if (request.DelayMs < 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Delay khong duoc am."));
        }

        for (var i = 1; i <= 10; i++)
        {
            var line = $"{request.Number} x {i} = {request.Number * i}";
            await responseStream.WriteAsync(
                new TableRow { Step = i, Line = line },
                context.CancellationToken);

            Console.WriteLine($"[Server] da gui dong {i}: {line}");

            if (request.DelayMs > 0 && i < 10)
            {
                await Task.Delay(request.DelayMs, context.CancellationToken);
            }
        }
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
        if (request.From < 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Gia tri dem nguoc phai >= 0."));
        }

        for (var i = request.From; i >= 0; i--)
        {
            await responseStream.WriteAsync(
                new CountdownTick { Value = i },
                context.CancellationToken);

            Console.WriteLine($"[Server] Countdown: {i}");

            if (i > 0)
            {
                await Task.Delay(1000, context.CancellationToken);
            }
        }
    }
}
