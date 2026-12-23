using CalcGrpc;
using Grpc.Core;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGrpc();

var app = builder.Build();

app.MapGrpcService<CalculatorService>();
app.MapGet("/", () => "Calc gRPC service is running.");

app.Run();

public sealed class CalculatorService : Calculator.CalculatorBase
{
    public override Task<CalcReply> Add(CalcRequest request, ServerCallContext context)
    {
        return Task.FromResult(new CalcReply { Result = request.A + request.B });
    }

    public override Task<CalcReply> Subtract(CalcRequest request, ServerCallContext context)
    {
        return Task.FromResult(new CalcReply { Result = request.A - request.B });
    }

    public override Task<CalcReply> Multiply(CalcRequest request, ServerCallContext context)
    {
        return Task.FromResult(new CalcReply { Result = request.A * request.B });
    }

    public override Task<CalcReply> Divide(CalcRequest request, ServerCallContext context)
    {
        if (request.B == 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Cannot divide by zero."));
        }

        return Task.FromResult(new CalcReply { Result = request.A / request.B });
    }

    public override async Task MultiplicationTable(
        TableRequest request,
        IServerStreamWriter<TableRow> responseStream,
        ServerCallContext context)
    {
        var delayMs = Math.Max(0, request.DelayMs);

        for (var step = 1; step <= 10; step++)
        {
            await responseStream.WriteAsync(new TableRow
            {
                Step = step,
                Line = $"{request.Number} x {step} = {request.Number * step}"
            });

            if (delayMs > 0)
            {
                await Task.Delay(delayMs, context.CancellationToken);
            }
        }
    }
}
