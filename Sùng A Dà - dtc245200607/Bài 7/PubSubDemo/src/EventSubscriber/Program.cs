using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var pattern = args.FirstOrDefault() ?? "order.*";
var factory = new ConnectionFactory { HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost", ClientProvidedName = $"EventSubscriber-{pattern}-{StudentInfo.Mssv}" };
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(EventNames.Exchange, ExchangeType.Topic, durable: true, autoDelete: false);
var queue = $"demo.subscriber.{pattern.Replace("*", "star").Replace("#", "hash")}";
await channel.QueueDeclareAsync(queue, durable: false, exclusive: true, autoDelete: true);
await channel.QueueBindAsync(queue, EventNames.Exchange, pattern);
Console.WriteLine($"{StudentInfo.Tag} Subscriber dang lang nghe: exchange={EventNames.Exchange}, pattern={pattern}");
Console.WriteLine($"{StudentInfo.Tag} Queue: {queue}");
var processed = new ConcurrentDictionary<string, byte>();
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var json = Encoding.UTF8.GetString(ea.Body.Span);
    var evt = JsonSerializer.Deserialize<DemoEvent>(json);
    if (evt is null) { await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false); return; }
    if (!processed.TryAdd(evt.EventId, 0))
    {
        Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Bo qua trung {evt.EventId}");
        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false); return;
    }
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Nhan: {evt.EventId} [{ea.RoutingKey}] v{evt.Version} - {evt.Message}");
    await Task.Delay(500);
    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};
await channel.BasicConsumeAsync(queue, autoAck: false, consumer);
Console.WriteLine($"{StudentInfo.Tag} Nhan Ctrl+C de dung.");
await Task.Delay(Timeout.InfiniteTimeSpan);
