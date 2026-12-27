using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;

var factory = new ConnectionFactory { HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost", ClientProvidedName = $"EventPublisher-{StudentInfo.Mssv}" };
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(EventNames.Exchange, ExchangeType.Topic, durable: true, autoDelete: false);
var mode = args.FirstOrDefault() ?? "all";
var count = args.Length > 1 && int.TryParse(args[1], out var n) ? n : 1;
string Id() => $"EVT-{StudentInfo.Last4}-{Guid.NewGuid():N}"[..19];
async Task Send(string key, string id, string version, string message, bool priority = false)
{
    object evt = priority
        ? new { EventId = id, EventType = key, Message = message, Version = version, Timestamp = DateTimeOffset.UtcNow, Priority = "High" }
        : new DemoEvent(id, key, message, version, DateTimeOffset.UtcNow);
    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(evt));
    await channel.BasicPublishAsync(EventNames.Exchange, key, false,
        new BasicProperties { ContentType = "application/json", MessageId = id, Type = key, Persistent = true }, body);
    Console.WriteLine($"{StudentInfo.Tag} Da phat {id} key={key}");
}
if (mode == "all") foreach (var key in RoutingKeys.All) await Send(key, Id(), "1.0", $"Su kien {key}");
else if (mode == "dup") { var id = Id(); await Send("order.paid", id, "1.0", "Lan 1"); await Send("order.paid", id, "1.0", "Lan 2"); }
else if (mode == "v2") await Send("order.created", Id(), "2.0", "Phien ban 2 co Priority", true);
else for (var i = 0; i < count; i++) await Send(mode, Id(), "1.0", $"Su kien {mode} #{i + 1}");
