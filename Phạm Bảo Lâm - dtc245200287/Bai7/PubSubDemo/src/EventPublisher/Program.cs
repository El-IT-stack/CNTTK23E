using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;

var mode = args.Length > 0 ? args[0] : "all";
var count = args.Length > 1 && int.TryParse(args[1], out var n)
    ? n : 1;

var factory = new ConnectionFactory
{
    HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName")
        ?? "localhost",
    UserName = Environment.GetEnvironmentVariable("RabbitMQ__UserName")
        ?? "guest",
    Password = Environment.GetEnvironmentVariable("RabbitMQ__Password")
        ?? "guest",
    ClientProvidedName = $"EventPublisher-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false,
    arguments: null
);

string NextId() =>
    $"EVT-{StudentInfo.Last4}-{Guid.NewGuid().ToString("N")[..6]}";

switch (mode)
{
    case "all":
        foreach (var key in RoutingKeys.All)
            await PublishAsync(key, NextId(), $"Su kien {key}", "1.0");
        break;

    case "dup":
        var id = NextId();

        await PublishAsync(
            RoutingKeys.OrderPaid, id,
            "Thanh toan don hang (lan 1)", "1.0"
        );

        await PublishAsync(
            RoutingKeys.OrderPaid, id,
            "Thanh toan don hang (lan 2 - TRUNG)", "1.0"
        );
        break;

    case "v2":
        await PublishV2Async(RoutingKeys.OrderCreated, NextId());
        break;

    default:
        for (var i = 0; i < count; i++)
            await PublishAsync(
                mode, NextId(), $"Su kien {mode} #{i + 1}", "1.0"
            );
        break;
}

Console.WriteLine(
    $"{StudentInfo.Tag} Xong. Publisher khong biet ai da nhan."
);

async Task PublishAsync(
    string routingKey,
    string eventId,
    string message,
    string version)
{
    var evt = new DemoEvent(
        eventId, routingKey, message, version, DateTimeOffset.UtcNow
    );

    await SendAsync(routingKey, eventId, JsonSerializer.Serialize(evt));
}

async Task PublishV2Async(string routingKey, string eventId)
{
    var evt = new
    {
        EventId = eventId,
        EventType = routingKey,
        Message = "Don hang moi (phien ban 2.0, co Priority)",
        Version = "2.0",
        Timestamp = DateTimeOffset.UtcNow,
        Priority = "High"
    };

    await SendAsync(routingKey, eventId, JsonSerializer.Serialize(evt));
}

async Task SendAsync(string routingKey, string eventId, string json)
{
    var body = Encoding.UTF8.GetBytes(json);

    var properties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = eventId,
        Type = routingKey,
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: EventNames.Exchange,
        routingKey: routingKey,
        mandatory: false,
        basicProperties: properties,
        body: body
    );

    Console.WriteLine(
        $"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] " +
        $"Da phat {eventId} key={routingKey} ({body.Length} byte)"
    );
}