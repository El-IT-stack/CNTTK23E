using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;

if (args.Length > 0 && args[0] == "--contract")
{
    Console.WriteLine($"{StudentInfo.Tag} Exchange se dung: {EventNames.Exchange}");
    Console.WriteLine($"{StudentInfo.Tag} So routing key: {RoutingKeys.All.Length}");
    Console.WriteLine($"{StudentInfo.Tag} Vi du EventId: EVT-{StudentInfo.Last4}-{Guid.NewGuid().ToString("N")[..6]}");
    return;
}
var factory = new ConnectionFactory
{
    HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost",
    Port = int.TryParse(Environment.GetEnvironmentVariable("Demo__Port"), out var port) ? port : 5672,
    ClientProvidedName = $"EventPublisher-{StudentInfo.Mssv}"
};
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
var exchangeType = Environment.GetEnvironmentVariable("Demo__ExchangeType") ?? ExchangeType.Topic;
await channel.ExchangeDeclareAsync(EventNames.Exchange, exchangeType,
    durable: true, autoDelete: false);

if (args.Length > 0 && args[0] == "--declare-only")
{
    Console.WriteLine($"{StudentInfo.Tag} Da khai bao exchange {EventNames.Exchange} (topic). Nhan Enter de thoat...");
    Console.ReadLine();
    return;
}
var mode = args.Length > 0 ? args[0] : "all";
var count = args.Length > 1 && int.TryParse(args[1], out var n) ? n : 1;
string NextId() => $"EVT-{StudentInfo.Last4}-{Guid.NewGuid().ToString("N")[..6]}";

switch (mode)
{
    case "all":
        foreach (var key in RoutingKeys.All)
            await PublishAsync(key, NextId(), $"Su kien {key}", "1.0");
        break;
    case "dup":
        var id = NextId();
        await PublishAsync(RoutingKeys.OrderPaid, id, "Thanh toan don hang (lan 1)", "1.0");
        await PublishAsync(RoutingKeys.OrderPaid, id, "Thanh toan don hang (lan 2 - TRUNG)", "1.0");
        break;
    case "v2":
        var eventId = NextId();
        var extended = new
        {
            EventId = eventId, EventType = RoutingKeys.OrderCreated,
            Message = "Don hang moi (phien ban 2.0, co Priority)",
            Version = "2.0", Timestamp = DateTimeOffset.UtcNow, Priority = "High"
        };
        await SendAsync(RoutingKeys.OrderCreated, eventId, JsonSerializer.Serialize(extended));
        break;
    default:
        for (var i = 0; i < count; i++)
            await PublishAsync(mode, NextId(), $"Su kien {mode} #{i + 1}", "1.0");
        break;
}
Console.WriteLine($"{StudentInfo.Tag} Xong. Publisher khong biet ai da nhan.");

Task PublishAsync(string key, string id, string message, string version) =>
    SendAsync(key, id, JsonSerializer.Serialize(new DemoEvent(id, key, message, version, DateTimeOffset.UtcNow)));

async Task SendAsync(string key, string id, string json)
{
    var body = Encoding.UTF8.GetBytes(json);
    var properties = new BasicProperties
    {
        ContentType = "application/json", MessageId = id, Type = key, Persistent = true
    };
    await channel.BasicPublishAsync(EventNames.Exchange, key, mandatory: false,
        basicProperties: properties, body: body);
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da phat {id} key={key} ({body.Length} byte)");
}


