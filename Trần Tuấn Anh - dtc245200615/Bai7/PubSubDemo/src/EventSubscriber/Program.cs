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
Console.WriteLine($"{StudentInfo.Tag} Dang nghe exchange={EventNames.Exchange}, pattern={pattern}, queue={queue}");
var ids = new ConcurrentDictionary<string, byte>();
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    try
    {
        var evt = JsonSerializer.Deserialize<DemoEvent>(Encoding.UTF8.GetString(delivery.Body.Span));
        if (evt is null) { await channel.BasicNackAsync(delivery.DeliveryTag, false, false); return; }
        if (!ids.TryAdd(evt.EventId, 0)) Console.WriteLine($"{StudentInfo.Tag} Bo qua trung lap: {evt.EventId}");
        else Console.WriteLine($"{StudentInfo.Tag} Nhan: {evt.EventId} [{delivery.RoutingKey}] v{evt.Version} - {evt.Message}");
        await channel.BasicAckAsync(delivery.DeliveryTag, false);
    }
    catch (JsonException) { await channel.BasicNackAsync(delivery.DeliveryTag, false, false); }
};
await channel.BasicConsumeAsync(queue, autoAck: false, consumer);
Console.WriteLine("Nhan Ctrl+C de dung.");
await Task.Delay(Timeout.InfiniteTimeSpan);
