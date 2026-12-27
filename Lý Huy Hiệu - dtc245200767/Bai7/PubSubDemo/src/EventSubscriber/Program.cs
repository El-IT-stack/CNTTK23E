using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var port = int.TryParse(Environment.GetEnvironmentVariable("RabbitMQ__Port"), out var envPort) ? envPort : 5673;
var bindingPattern = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]) ? args[0].Trim() : "order.*";
var sanitizedPattern = bindingPattern.Replace("*", "star").Replace("#", "hash");
var queueName = $"demo.subscriber.{sanitizedPattern}";

var processedIds = new ConcurrentDictionary<string, byte>();
var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

var factory = new ConnectionFactory
{
    HostName = hostName,
    Port = port,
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

Console.WriteLine($"{StudentInfo.Tag} Subscriber da san sang | Pattern: {bindingPattern} | Queue: {queueName}");
Console.WriteLine($"{StudentInfo.Tag} Nhan Ctrl+C de dung...");

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    DemoEvent? evt = null;
    try
    {
        var json = Encoding.UTF8.GetString(ea.Body.ToArray());
        evt = JsonSerializer.Deserialize<DemoEvent>(json, jsonOptions);
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Loi JSON: {ex.Message}");
    }

    if (evt is null)
    {
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    if (!processedIds.TryAdd(evt.EventId, 0))
    {
        Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Bo qua trung lap: {evt.EventId}");
        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
        return;
    }

    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Nhan: {evt.EventId} [{ea.RoutingKey}] v{evt.Version} - {evt.Message}");
    await Task.Delay(500);
    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: queueName,
    autoAck: false,
    consumer: consumer);

var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    tcs.TrySetResult();
};

await tcs.Task;
