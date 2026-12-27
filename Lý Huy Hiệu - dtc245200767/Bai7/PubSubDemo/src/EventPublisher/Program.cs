using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var port = int.TryParse(Environment.GetEnvironmentVariable("RabbitMQ__Port"), out var envPort) ? envPort : 5673;
var mode = args.Length > 0 ? args[0].Trim() : "all";

var factory = new ConnectionFactory
{
    HostName = hostName,
    Port = port,
    ClientProvidedName = $"EventPublisher-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false);

static string NewEventId() =>
    $"EVT-{StudentInfo.Last4}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

async Task PublishEventAsync(string routingKey, object payload, string eventId, string eventType)
{
    var json = JsonSerializer.Serialize(payload);
    var body = Encoding.UTF8.GetBytes(json);

    var props = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = eventId,
        Type = eventType,
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: EventNames.Exchange,
        routingKey: routingKey,
        mandatory: false,
        basicProperties: props,
        body: body);

    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da phat: {eventId} [{routingKey}]");
}

switch (mode.ToLowerInvariant())
{
    case "all":
        foreach (var routingKey in RoutingKeys.All)
        {
            var eventId = NewEventId();
            var evt = new DemoEvent(
                EventId: eventId,
                EventType: routingKey,
                Message: $"Su kien {routingKey} tu {StudentInfo.Mssv}",
                Version: "1.0",
                Timestamp: DateTimeOffset.UtcNow);
            await PublishEventAsync(routingKey, evt, eventId, routingKey);
        }
        break;

    case "dup":
    {
        var eventId = NewEventId();
        var evt = new DemoEvent(
            EventId: eventId,
            EventType: RoutingKeys.OrderPaid,
            Message: $"Su kien trung lap {RoutingKeys.OrderPaid} tu {StudentInfo.Mssv}",
            Version: "1.0",
            Timestamp: DateTimeOffset.UtcNow);

        await PublishEventAsync(RoutingKeys.OrderPaid, evt, eventId, RoutingKeys.OrderPaid);
        await PublishEventAsync(RoutingKeys.OrderPaid, evt, eventId, RoutingKeys.OrderPaid);
        break;
    }

    case "v2":
    {
        var eventId = NewEventId();
        var evtV2 = new
        {
            EventId = eventId,
            EventType = RoutingKeys.OrderCreated,
            Message = $"Su kien v2 {RoutingKeys.OrderCreated} (Priority=High) tu {StudentInfo.Mssv}",
            Version = "2.0",
            Timestamp = DateTimeOffset.UtcNow,
            Priority = "High"
        };

        await PublishEventAsync(RoutingKeys.OrderCreated, evtV2, eventId, RoutingKeys.OrderCreated);
        break;
    }

    default:
    {
        var routingKey = mode;
        var count = 1;
        if (args.Length > 1 && int.TryParse(args[1], out var parsedCount) && parsedCount > 0)
        {
            count = parsedCount;
        }

        for (var i = 1; i <= count; i++)
        {
            var eventId = NewEventId();
            var evt = new DemoEvent(
                EventId: eventId,
                EventType: routingKey,
                Message: $"Su kien tuy chinh #{i}/{count} [{routingKey}] tu {StudentInfo.Mssv}",
                Version: "1.0",
                Timestamp: DateTimeOffset.UtcNow);
            await PublishEventAsync(routingKey, evt, eventId, routingKey);
        }
        break;
    }
}

Console.WriteLine($"{StudentInfo.Tag} Hoan tat che do '{mode}'.");
