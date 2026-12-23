using CalcGrpc;
using Grpc.Core;

namespace CalcGrpcService.Services;

public class CalculatorService : Calculator.CalculatorBase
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
            throw new RpcException(new Status(
                StatusCode.InvalidArgument, "Khong the chia cho 0."));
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
            throw new RpcException(new Status(
                StatusCode.InvalidArgument, "So phai tu 1 den 9."));
        }

        var delayMs = request.DelayMs > 0 ? request.DelayMs : 200;

        try
        {
            for (var i = 1; i <= 10; i++)
            {
                context.CancellationToken.ThrowIfCancellationRequested();

                var line = $"{request.Number} x {i} = {request.Number * i}";
                await responseStream.WriteAsync(new TableRow
                {
                    Step = i,
                    Line = line
                });

                Console.WriteLine($"[Server] da gui dong {i}: {line}");

                await Task.Delay(delayMs, context.CancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("[Server] Service method MultiplicationTable canceled");
            throw;
        }
    }

    // Luyen tap Bai A (Slide 45-46)
    public override Task<CalcReply> Sqrt(SqrtRequest request, ServerCallContext context)
    {
        if (request.Value < 0)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument, "So am khong co can bac hai."));
        }

        return Task.FromResult(new CalcReply { Result = Math.Sqrt(request.Value) });
    }

    // Luyen tap Bai B (Slide 45-46)
    public override async Task Countdown(
        CountdownRequest request,
        IServerStreamWriter<CountdownTick> responseStream,
        ServerCallContext context)
    {
        if (request.From < 0)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument, "Gia tri bat dau phai >= 0."));
        }

        try
        {
            for (var n = request.From; n >= 0; n--)
            {
                context.CancellationToken.ThrowIfCancellationRequested();

                await responseStream.WriteAsync(new CountdownTick { Value = n });
                Console.WriteLine($"[Server] Countdown tick: {n}");

                if (n > 0)
                {
                    await Task.Delay(1000, context.CancellationToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("[Server] Service method Countdown canceled");
            throw;
        }
    }
}
