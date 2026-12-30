using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var pattern = args.Length > 0 ? args[0] : "order.*";
var deduplicate = !args.Contains("--no-dedup");

var factory = new ConnectionFactory
{
    HostName = "localhost",
    ClientProvidedName =
        $"EventSubscriber-{pattern}-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false,
    arguments: null);

var queueName =
    $"demo.subscriber.{pattern.Replace("*", "star").Replace("#", "hash")}";
queueName += Environment.GetEnvironmentVariable("Demo__QueueSuffix") ?? "";

await channel.QueueDeclareAsync(
    queue: queueName,
    durable: false,
    exclusive: true,
    autoDelete: true,
    arguments: null);

await channel.QueueBindAsync(
    queue: queueName,
    exchange: EventNames.Exchange,
    routingKey: pattern,
    arguments: null);

Console.WriteLine(
    $"{StudentInfo.Tag} Dang lang nghe: {pattern}");
Console.WriteLine(
    $"{StudentInfo.Tag} Queue: {queueName}");

var processedIds = new ConcurrentDictionary<string, byte>();

var consumer = new AsyncEventingBasicConsumer(channel);

consumer.ReceivedAsync += async (_, eventArgs) =>
{
    var json = Encoding.UTF8.GetString(eventArgs.Body.Span);
    DemoEvent? evt;
    try { evt = JsonSerializer.Deserialize<DemoEvent>(json); }
    catch (JsonException)
    {
        Console.WriteLine($"{StudentInfo.Tag} JSON khong hop le: nack, khong requeue.");
        await channel.BasicNackAsync(eventArgs.DeliveryTag, false, false);
        return;
    }

    if (evt is null)
    {
        await channel.BasicNackAsync(
            eventArgs.DeliveryTag,
            multiple: false,
            requeue: false);
        return;
    }

    if (deduplicate && !processedIds.TryAdd(evt.EventId, 0))
    {
        Console.WriteLine(
            $"{StudentInfo.Tag} Bo qua trung lap: {evt.EventId}");

        await channel.BasicAckAsync(
            eventArgs.DeliveryTag,
            multiple: false);
        return;
    }

    Console.WriteLine(
        $"{StudentInfo.Tag} Nhan: {evt.EventId} " +
        $"[{eventArgs.RoutingKey}] v{evt.Version} - {evt.Message}");

    await Task.Delay(500);

    await channel.BasicAckAsync(
        eventArgs.DeliveryTag,
        multiple: false);
};

await channel.BasicConsumeAsync(
    queue: queueName,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"{StudentInfo.Tag} Nhan Ctrl+C de dung.");
await Task.Delay(Timeout.InfiniteTimeSpan);
