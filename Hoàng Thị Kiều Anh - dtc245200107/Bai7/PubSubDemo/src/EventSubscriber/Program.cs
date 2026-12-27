using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var pattern = args.FirstOrDefault() ?? "order.*";
var exclusive = args.Skip(1).Any(a => a.Equals("exclusive", StringComparison.OrdinalIgnoreCase));
var queue = $"demo.subscriber.{pattern.Replace("*", "star").Replace("#", "hash")}.{StudentInfo.Mssv}";
var factory = new ConnectionFactory { HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost", ClientProvidedName = $"EventSubscriber-{pattern}-{StudentInfo.Mssv}" };
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(EventNames.Exchange, ExchangeType.Topic, durable: true, autoDelete: false);
await channel.QueueDeclareAsync(queue, durable: false, exclusive, autoDelete: true, arguments: null);
await channel.QueueBindAsync(queue, EventNames.Exchange, pattern);
var processed = new ConcurrentDictionary<string, byte>();
var counts = new ConcurrentDictionary<string, int>();
Console.WriteLine($"{StudentInfo.Tag} Listening {EventNames.Exchange} pattern={pattern} queue={queue}");
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    try
    {
        var evt = JsonSerializer.Deserialize<DemoEvent>(Encoding.UTF8.GetString(delivery.Body.Span));
        if (evt is null) { await channel.BasicNackAsync(delivery.DeliveryTag, false, false); return; }
        if (!processed.TryAdd(evt.EventId, 0))
        {
            Console.WriteLine($"{StudentInfo.Tag} Duplicate ignored: {evt.EventId}");
            await channel.BasicAckAsync(delivery.DeliveryTag, false);
            return;
        }
        counts.AddOrUpdate(delivery.RoutingKey, 1, (_, n) => n + 1);
        Console.WriteLine($"{StudentInfo.Tag} Received {evt.EventId} [{delivery.RoutingKey}] v{evt.Version}; count={counts[delivery.RoutingKey]}");
        await channel.BasicAckAsync(delivery.DeliveryTag, false);
    }
    catch (JsonException ex)
    {
        Console.Error.WriteLine($"{StudentInfo.Tag} Invalid JSON: {ex.Message}");
        await channel.BasicNackAsync(delivery.DeliveryTag, false, false);
    }
};
await channel.BasicConsumeAsync(queue, autoAck: false, consumer);
Console.WriteLine("Press Ctrl+C to stop.");
await Task.Delay(Timeout.InfiniteTimeSpan);
