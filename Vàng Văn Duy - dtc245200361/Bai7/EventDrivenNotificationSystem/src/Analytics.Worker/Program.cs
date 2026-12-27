using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var factory = new ConnectionFactory
{
    HostName = hostName,
    ClientProvidedName = $"Analytics.Worker-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.ExchangeDeclareAsync(
    exchange: MessagingNames.SubmissionEventsExchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false);

await channel.QueueDeclareAsync(
    queue: MessagingNames.AnalyticsQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

await channel.QueueBindAsync(
    queue: MessagingNames.AnalyticsQueue,
    exchange: MessagingNames.SubmissionEventsExchange,
    routingKey: "submission.*");

await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

var countedEvents = new ConcurrentDictionary<string, byte>();
var receivedCount = 0;
var gradedCount = 0;
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, eventArgs) =>
{
    try
    {
        using var document = JsonDocument.Parse(eventArgs.Body);
        var root = document.RootElement;
        if (!root.TryGetProperty("SubmissionId", out var idProperty) &&
            !root.TryGetProperty("submissionId", out idProperty))
        {
            await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false);
            return;
        }

        var submissionId = idProperty.GetInt32();
        var key = $"{eventArgs.RoutingKey}:{submissionId}";
        if (countedEvents.TryAdd(key, 0))
        {
            if (eventArgs.RoutingKey == MessagingNames.SubmissionReceivedRoutingKey)
                Interlocked.Increment(ref receivedCount);
            else if (eventArgs.RoutingKey == MessagingNames.SubmissionGradedRoutingKey)
                Interlocked.Increment(ref gradedCount);
        }

        var body = Encoding.UTF8.GetString(eventArgs.Body.Span);
        Console.WriteLine(
            $"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] {eventArgs.RoutingKey} {body}");
        Console.WriteLine(
            $"{StudentInfo.Tag}     Thong ke: da nhan {Volatile.Read(ref receivedCount)} bai, da cham {Volatile.Read(ref gradedCount)} bai");

        await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
    }
    catch (Exception exception) when (
        exception is JsonException or InvalidOperationException or FormatException)
    {
        Console.Error.WriteLine($"{StudentInfo.Tag} Event JSON khong hop le: {exception.Message}");
        await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false);
    }
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.AnalyticsQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker dang nghe submission.received + submission.graded");
await Task.Delay(Timeout.InfiniteTimeSpan);
