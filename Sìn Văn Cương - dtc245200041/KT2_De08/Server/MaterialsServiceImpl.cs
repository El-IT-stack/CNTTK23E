using System.Text;
using System.Text.Json;
using Grpc.Core;
using RabbitMQ.Client;
using Workshop.Grpc;

namespace Server.Services;

public sealed record MaterialSlipMessage(string SlipCode, string ItemCode, int Quantity);

public class MaterialsServiceImpl : MaterialsService.MaterialsServiceBase
{
    private const string QueueName = "workshop.materials";
    private readonly IConnection _connection;

    public MaterialsServiceImpl(IConnection connection)
    {
        _connection = connection;
    }

    public override async Task<IssueMaterialsReply> IssueMaterials(
        IssueMaterialsRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.ItemCode) || request.Quantity < 1)
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Ma mat hang khong duoc de trong va so luong phai lon hon hoac bang 1."));
        }

        var slipCode = $"VT-{Guid.NewGuid():N}"[..11].ToUpperInvariant();
        var message = new MaterialSlipMessage(slipCode, request.ItemCode.Trim(), request.Quantity);
        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));

        await using var channel = await _connection.CreateChannelAsync();
        await channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null);

        var properties = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = slipCode,
            Persistent = true
        };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: QueueName,
            mandatory: false,
            basicProperties: properties,
            body: body);

        return new IssueMaterialsReply
        {
            SlipCode = slipCode
        };
    }
}