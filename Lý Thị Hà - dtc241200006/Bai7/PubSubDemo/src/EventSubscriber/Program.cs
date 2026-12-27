using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var bindingPattern = args.Length > 0 ? args[0] : "#";
var queueName = $"demo.subscriber.{bindingPattern.Replace("*", "star").Replace("#", "hash")}";

var factory = new ConnectionFactory
{
    HostName = "localhost",
    ClientProvidedName = $"EventSubscriber-{bindingPattern}-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false);

await channel.QueueDeclareAsync(
    queue: queueName,
    durable: false,
    exclusive: true,
    autoDelete: true);

await channel.QueueBindAsync(
    queue: queueName,
    exchange: EventNames.Exchange,
    routingKey: bindingPattern);

Console.WriteLine($"{StudentInfo.Tag} Subscriber dang lang nghe pattern '{bindingPattern}' tren queue '{queueName}'. Nhan Ctrl+C de dung.");

var processedIds = new ConcurrentDictionary<string, byte>();
var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());

    try
    {
        var evt = JsonSerializer.Deserialize<DemoEvent>(rawJson, jsonOptions);
        if (evt is null || string.IsNullOrWhiteSpace(evt.EventId))
        {
            Console.WriteLine($"{StudentInfo.Tag} [{bindingPattern}] Payload khong hop le -> NACK (khong requeue).");
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
            return;
        }

        if (!processedIds.TryAdd(evt.EventId, 0))
        {
            Console.WriteLine($"{StudentInfo.Tag} [{bindingPattern}] Bo qua trung lap: {evt.EventId}");
            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
            return;
        }

        Console.WriteLine(
            $"{StudentInfo.Tag} [{bindingPattern}] Nhan [{ea.RoutingKey}] {evt.EventId} (v{evt.Version}) @ {evt.Timestamp:HH:mm:ss}: {evt.Message}");

        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"{StudentInfo.Tag} [{bindingPattern}] Loi parse JSON: {ex.Message} -> NACK.");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
    }
};

await channel.BasicConsumeAsync(
    queue: queueName,
    autoAck: false,
    consumer: consumer);

var stopSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stopSignal.TrySetResult();
};

await stopSignal.Task;
Console.WriteLine($"{StudentInfo.Tag} Subscriber '{bindingPattern}' da dung.");
