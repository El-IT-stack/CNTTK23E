
using Grpc.Core;
using CalcGrpc;

public class CalculatorService : Calculator.CalculatorBase
{
    // Phép cộng
    public override Task<CalcReply> Add(
        CalcRequest request, ServerCallContext context)
    {
        return Task.FromResult(new CalcReply
        {
            Result = request.A + request.B
        });
    }

    // Phép trừ
    public override Task<CalcReply> Subtract(
        CalcRequest request, ServerCallContext context)
    {
        return Task.FromResult(new CalcReply
        {
            Result = request.A - request.B
        });
    }

    // Phép nhân
    public override Task<CalcReply> Multiply(
        CalcRequest request, ServerCallContext context)
    {
        return Task.FromResult(new CalcReply
        {
            Result = request.A * request.B
        });
    }

    // Phép chia
    public override Task<CalcReply> Divide(
        CalcRequest request, ServerCallContext context)
    {
        if (request.B == 0)
        {
            throw new RpcException(
                new Status(StatusCode.InvalidArgument,
                "Không thể chia cho 0"));
        }

        return Task.FromResult(new CalcReply
        {
            Result = request.A / request.B
        });
    }

    // Server Streaming: Bảng cửu chương
    public override async Task MultiplicationTable(
        TableRequest request,
        IServerStreamWriter<TableRow> responseStream,
        ServerCallContext context)
    {
        for (int i = 1; i <= 10; i++)
        {
            await responseStream.WriteAsync(new TableRow
            {
                Multiplier = i,
                Result = request.Number * i
            });
        }
    }
}
