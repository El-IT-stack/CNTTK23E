using CalcGrpc;
using Grpc.Core;

namespace CalcGrpcService.Services;

public class CalculatorService : Calculator.CalculatorBase
{
    private readonly ILogger<CalculatorService> _logger;

    public CalculatorService(ILogger<CalculatorService> logger)
    {
        _logger = logger;
    }

    public override Task<CalcReply> Add(
        CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply { Result = request.A + request.B });

    public override Task<CalcReply> Subtract(
        CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply { Result = request.A - request.B });

    public override Task<CalcReply> Multiply(
        CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply { Result = request.A * request.B });

    public override Task<CalcReply> Divide(
        CalcRequest request, ServerCallContext context)
    {
        if (request.B == 0)
            throw new RpcException(new Status(
                StatusCode.InvalidArgument, "Khong the chia cho 0."));
        return Task.FromResult(new CalcReply { Result = request.A / request.B });
    }

    public override async Task MultiplicationTable(
        TableRequest request,
        IServerStreamWriter<TableRow> responseStream,
        ServerCallContext context)
    {
        try
        {
            for (var i = 1; i <= 10; i++)
            {
                var line = $"{request.Number} x {i} = {request.Number * i}";
                await responseStream.WriteAsync(new TableRow
                {
                    Step = i,
                    Line = line
                }, context.CancellationToken);

                Console.WriteLine($"[Server] da gui dong {i}: {line}");

                if (request.DelayMs > 0)
                {
                    await Task.Delay(request.DelayMs, context.CancellationToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Service method MultiplicationTable canceled");
            throw;
        }
    }
}
