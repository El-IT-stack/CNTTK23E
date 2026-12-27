using System.Globalization;
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;

var mode = args.FirstOrDefault()?.ToLowerInvariant() ?? "default";
var count = args.Length > 1 && int.TryParse(args[1], out var parsed) ? Math.Clamp(parsed, 1, 100) : 5;
var host = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var factory = new ConnectionFactory { HostName = host, ClientProvidedName = $"EventPublisher-{StudentInfo.Mssv}" };
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(EventNames.Exchange, ExchangeType.Topic, durable: true, autoDelete: false);

if (mode == "v2")
{
    var upgraded = new { EventId = $"EVT-{StudentInfo.Last4}-{Guid.NewGuid():N}"[..19], EventType = "order.created", Message = "Order created (schema v2)", Version = "2.0", Timestamp = DateTimeOffset.UtcNow, Priority = 3 };
    await PublishAsync(RoutingKeys.OrderCreated, upgraded.EventId, upgraded, "2.0");
    return;
}

if (mode is not ("default" or "dup") && string.IsNullOrWhiteSpace(mode))
    throw new ArgumentException("Routing key must not be empty.");

for (var i = 0; i < count; i++)
{
    var key = mode is "default" or "dup" ? RoutingKeys.All[i % RoutingKeys.All.Length] : mode;
    var id = $"EVT-{StudentInfo.Last4}-{Guid.NewGuid():N}"[..19];
    var message = new DemoEvent(id, key, $"Bai 7 event {i + 1}", "1.0", DateTimeOffset.UtcNow);
    await PublishAsync(key, id, message, "1.0");
    if (mode == "dup") await PublishAsync(key, id, message, "1.0");
}

async Task PublishAsync(string routingKey, string id, object message, string version)
{
    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
    var props = new BasicProperties { ContentType = "application/json", MessageId = id, Type = nameof(DemoEvent), Persistent = true, Headers = new Dictionary<string, object?> { ["schema-version"] = Encoding.UTF8.GetBytes(version) } };
    await channel.BasicPublishAsync(EventNames.Exchange, routingKey, mandatory: false, basicProperties: props, body: body);
    Console.WriteLine($"{StudentInfo.Tag} Da phat {id} [{routingKey}] v{version}");
}
