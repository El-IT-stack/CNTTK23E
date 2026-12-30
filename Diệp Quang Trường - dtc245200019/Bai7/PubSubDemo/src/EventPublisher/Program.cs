// ===== Bai 7 - PI 7.2: EventPublisher = BEN PHAT su kien (Ma nguon 7.2 + 7.4) =====
// Publisher KHONG biet ai nhan, KHONG khai bao hang doi: chi gui vao topic exchange kem routing key.
// Cach chay (trong thu muc PubSubDemo):
//   dotnet run --project src/EventPublisher                    -> phat 5 su kien (du 5 routing key)
//   dotnet run --project src/EventPublisher -- order.created 3 -> phat 3 su kien order.created
//   dotnet run --project src/EventPublisher -- order.created.v2 -> routing key 3 cap (thu * va #)
//   dotnet run --project src/EventPublisher -- dup             -> phat 1 su kien HAI LAN cung EventId
//   dotnet run --project src/EventPublisher -- v2              -> phat su kien phien ban 2.0 (them Priority)
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var mode = args.Length > 0 ? args[0] : "all";
var count = args.Length > 1 && int.TryParse(args[1], out var n) ? n : 1;

var factory = new ConnectionFactory
{
    HostName = hostName,
    ClientProvidedName = $"EventPublisher-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

// Ma nguon 7.2: khai bao topic exchange (idempotent: khai bao lai cung tham so khong loi)
await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false,
    arguments: null);

// EventId = EVT-<4 so cuoi MSSV>-<6 ky tu ngau nhien>
string NextId() => $"EVT-{StudentInfo.Last4}-{Guid.NewGuid().ToString("N")[..6]}";

switch (mode)
{
    case "all":
        foreach (var key in RoutingKeys.All)
            await PublishAsync(key, NextId(), $"Su kien {key}", "1.0");
        break;

    case "dup":
        // Gia lap RabbitMQ GIAO LAI (at-least-once): cung EventId gui 2 lan
        var id = NextId();
        await PublishAsync(RoutingKeys.OrderPaid, id, "Thanh toan don hang (lan 1)", "1.0");
        await PublishAsync(RoutingKeys.OrderPaid, id, "Thanh toan don hang (lan 2 - TRUNG)", "1.0");
        break;

    case "v2":
        // Tuong thich tien: phien ban 2.0 THEM truong Priority, subscriber cu van doc duoc
        await PublishV2Async(RoutingKeys.OrderCreated, NextId());
        break;

    default:
        // mode la mot routing key bat ky, vi du order.created hoac order.created.v2
        for (var i = 0; i < count; i++)
            await PublishAsync(mode, NextId(), $"Su kien {mode} #{i + 1}", "1.0");
        break;
}

Console.WriteLine($"{StudentInfo.Tag} Xong. Publisher khong biet ai da nhan - do la viec cua exchange.");

// Ma nguon 7.4: publish su kien vao topic exchange voi routing key
async Task PublishAsync(string routingKey, string eventId, string message, string version)
{
    var evt = new DemoEvent(eventId, routingKey, message, version, DateTimeOffset.UtcNow);
    await SendAsync(routingKey, evt.EventId, evt.EventType, JsonSerializer.Serialize(evt));
}

async Task PublishV2Async(string routingKey, string eventId)
{
    // Khong doi record DemoEvent: dung kieu an danh co them truong Priority
    var evt = new
    {
        EventId = eventId,
        EventType = routingKey,
        Message = "Don hang moi (phien ban 2.0, co Priority)",
        Version = "2.0",
        Timestamp = DateTimeOffset.UtcNow,
        Priority = "High"
    };
    await SendAsync(routingKey, eventId, routingKey, JsonSerializer.Serialize(evt));
}

async Task SendAsync(string routingKey, string eventId, string eventType, string json)
{
    var body = Encoding.UTF8.GetBytes(json);
    var properties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = eventId,
        Type = eventType,
        Persistent = true
    };

    // Khac Bai 6: exchange = ten topic exchange (Bai 6 la string.Empty)
    await channel.BasicPublishAsync(
        exchange: EventNames.Exchange,
        routingKey: routingKey,
        mandatory: false,
        basicProperties: properties,
        body: body);

    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da phat {eventId} key={routingKey} ({body.Length} byte)");
}
