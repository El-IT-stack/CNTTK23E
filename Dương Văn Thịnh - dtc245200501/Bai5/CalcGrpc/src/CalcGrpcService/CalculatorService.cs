using CalcGrpc;
using Grpc.Core;

namespace CalcGrpcService;

public sealed class CalculatorService : Calculator.CalculatorBase
{
    public override Task<CalculationReply> Add(CalculationRequest request, ServerCallContext context) =>
        Reply(request.FirstNumber + request.SecondNumber);

    public override Task<CalculationReply> Subtract(CalculationRequest request, ServerCallContext context) =>
        Reply(request.FirstNumber - request.SecondNumber);

    public override Task<CalculationReply> Multiply(CalculationRequest request, ServerCallContext context) =>
        Reply(request.FirstNumber * request.SecondNumber);

    public override Task<CalculationReply> Divide(CalculationRequest request, ServerCallContext context)
    {
        if (request.SecondNumber == 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Cannot divide by zero."));
        }

        return Reply(request.FirstNumber / request.SecondNumber);
    }

    public override Task<CalculationReply> Sqrt(SqrtRequest request, ServerCallContext context)
    {
        if (request.Value < 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "A negative number has no real square root."));
        }

        return Reply(Math.Sqrt(request.Value));
    }

    public override async Task Countdown(CountdownRequest request, IServerStreamWriter<CountdownTick> responseStream, ServerCallContext context)
    {
        if (request.From < 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Countdown must start at zero or a positive number."));
        }

        for (var value = request.From; value > 0; value--)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            await responseStream.WriteAsync(new CountdownTick { Value = value });
            if (value > 1)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), context.CancellationToken);
            }
        }
    }

    private static Task<CalculationReply> Reply(double result) =>
        Task.FromResult(new CalculationReply { Result = result });
}
