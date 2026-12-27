using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var pattern = args.Length > 0 ? args[0] : "order.*";
var factory = new ConnectionFactory
{
    HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost",
    ClientProvidedName = $"EventSubscriber-{pattern}-{StudentInfo.Mssv}"
};
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(EventNames.Exchange, ExchangeType.Topic, durable: true, autoDelete: false);
var queueName = $"demo.subscriber.{pattern.Replace("*", "star").Replace("#", "hash")}";
await channel.QueueDeclareAsync(queueName, durable: false, exclusive: true, autoDelete: true);
await channel.QueueBindAsync(queueName, EventNames.Exchange, pattern);

Console.WriteLine($"{StudentInfo.Tag} Subscriber dang lang nghe: exchange={EventNames.Exchange}, pattern={pattern}");
Console.WriteLine($"{StudentInfo.Tag} Queue: {queueName}");
if (Environment.GetEnvironmentVariable("Demo__BindOnly") == "true")
{
    Console.WriteLine($"{StudentInfo.Tag} Buoc 5: chua nhan tin. Nhan Enter de thoat...");
    Console.ReadLine();
    return;
}
var processedIds = new ConcurrentDictionary<string, byte>();
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, args) =>
{
    var evt = JsonSerializer.Deserialize<DemoEvent>(Encoding.UTF8.GetString(args.Body.Span));
    if (evt is null)
    {
        await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false);
        return;
    }
    if (Environment.GetEnvironmentVariable("Demo__DisableDedup") != "true" && !processedIds.TryAdd(evt.EventId, 0))
    {
        Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Bo qua trung lap: {evt.EventId}");
        await channel.BasicAckAsync(args.DeliveryTag, multiple: false);
        return;
    }
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Nhan: {evt.EventId} [{args.RoutingKey}] v{evt.Version} - {evt.Message}");
    await Task.Delay(500);
    await channel.BasicAckAsync(args.DeliveryTag, multiple: false);
};
await channel.BasicConsumeAsync(queueName, autoAck: false, consumer: consumer);
Console.WriteLine($"{StudentInfo.Tag} Nhan Ctrl+C de dung.");
await Task.Delay(Timeout.InfiniteTimeSpan);

