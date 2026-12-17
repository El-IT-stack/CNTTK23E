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
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Khong the chia cho 0."));
        }

        return Task.FromResult(new CalcReply { Result = request.A / request.B });
    }

    public override async Task MultiplicationTable(
        TableRequest request,
        IServerStreamWriter<TableReply> responseStream,
        ServerCallContext context)
    {
        if (request.Number < 1 || request.Number > 9)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Number phai nam trong khoang tu 1 den 9."));
        }

        int delayMs = Math.Max(0, request.DelayMs);

        for (int i = 1; i <= 10; i++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            var reply = new TableReply
            {
                Number = request.Number,
                Multiplier = i,
                Product = request.Number * i,
                Text = $"{request.Number} x {i} = {request.Number * i}"
            };

            await responseStream.WriteAsync(reply, context.CancellationToken);

            if (delayMs > 0 && i < 10)
            {
                await Task.Delay(delayMs, context.CancellationToken);
            }
        }
    }
}

