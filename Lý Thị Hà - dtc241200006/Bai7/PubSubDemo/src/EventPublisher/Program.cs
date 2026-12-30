using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;

var mode = args.Length > 0 ? args[0] : "all";

var factory = new ConnectionFactory
{
    HostName = "localhost",
    ClientProvidedName = $"EventPublisher-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false);

var properties = new BasicProperties
{
    ContentType = "application/json",
    DeliveryMode = DeliveryModes.Persistent
};

async Task PublishPayloadAsync(string routingKey, object payload, string eventId, string summary)
{
    var json = JsonSerializer.Serialize(payload);
    var body = Encoding.UTF8.GetBytes(json);

    await channel.BasicPublishAsync(
        exchange: EventNames.Exchange,
        routingKey: routingKey,
        mandatory: false,
        basicProperties: properties,
        body: body);

    Console.WriteLine($"{StudentInfo.Tag} Da phat [{routingKey}] {eventId} - {summary}");
}

switch (mode)
{
    case "all":
        foreach (var key in RoutingKeys.All)
        {
            var evt = new DemoEvent(
                EventId: StudentInfo.NewEventId(),
                EventType: key,
                Message: $"Su kien {key} tu {StudentInfo.Mssv}",
                Version: "1.0",
                Timestamp: DateTimeOffset.UtcNow);

            await PublishPayloadAsync(key, evt, evt.EventId, evt.Message);
        }
        break;

    case "dup":
        var dupEvent = new DemoEvent(
            EventId: StudentInfo.NewEventId(),
            EventType: RoutingKeys.OrderPaid,
            Message: "Thanh toan don hang (gui trung lap 2 lan)",
            Version: "1.0",
            Timestamp: DateTimeOffset.UtcNow);

        await PublishPayloadAsync(RoutingKeys.OrderPaid, dupEvent, dupEvent.EventId, "Lan 1");
        await PublishPayloadAsync(RoutingKeys.OrderPaid, dupEvent, dupEvent.EventId, "Lan 2 (trung EventId)");
        break;

    case "v2":
        var v2EventId = StudentInfo.NewEventId();
        var v2Payload = new
        {
            EventId = v2EventId,
            EventType = RoutingKeys.OrderCreated,
            Message = "Don hang v2 co them truong Priority",
            Version = "2.0",
            Timestamp = DateTimeOffset.UtcNow,
            Priority = "High"
        };

        await PublishPayloadAsync(RoutingKeys.OrderCreated, v2Payload, v2EventId, "Payload v2 (Priority=High)");
        break;

    default:
        var count = args.Length > 1 && int.TryParse(args[1], out var n) && n > 0 ? n : 1;
        for (var i = 1; i <= count; i++)
        {
            var evt = new DemoEvent(
                EventId: StudentInfo.NewEventId(),
                EventType: mode,
                Message: $"Su kien tuy chinh #{i} ({mode})",
                Version: "1.0",
                Timestamp: DateTimeOffset.UtcNow);

            await PublishPayloadAsync(mode, evt, evt.EventId, evt.Message);
        }
        break;
}
