using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var rabbitMqHostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var factory = new ConnectionFactory
{
    HostName = rabbitMqHostName,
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
    routingKey: MessagingNames.SubmissionReceivedRoutingKey);
await channel.QueueBindAsync(
    queue: MessagingNames.AnalyticsQueue,
    exchange: MessagingNames.SubmissionEventsExchange,
    routingKey: MessagingNames.SubmissionGradedRoutingKey);

var countsByRoutingKey = new ConcurrentDictionary<string, int>();
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, eventArgs) =>
{
    try
    {
        var json = Encoding.UTF8.GetString(eventArgs.Body.Span);
        var isValidEvent = eventArgs.RoutingKey switch
        {
            MessagingNames.SubmissionReceivedRoutingKey =>
                JsonSerializer.Deserialize<SubmissionReceivedEvent>(json) is not null,
            MessagingNames.SubmissionGradedRoutingKey =>
                JsonSerializer.Deserialize<SubmissionGradedEvent>(json) is not null,
            _ => false
        };
        if (!isValidEvent)
        {
            Console.Error.WriteLine($"Nhan event khong hop le: {eventArgs.RoutingKey}");
            await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false);
            return;
        }

        var count = countsByRoutingKey.AddOrUpdate(
            eventArgs.RoutingKey,
            1,
            static (_, count) => count + 1);

        Console.WriteLine(
            $"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] {eventArgs.RoutingKey,-20} {json}");
        Console.WriteLine(
            $"{StudentInfo.Tag}     Thong ke: da nhan {countsByRoutingKey.GetValueOrDefault(MessagingNames.SubmissionReceivedRoutingKey)} bai, " +
            $"da cham {countsByRoutingKey.GetValueOrDefault(MessagingNames.SubmissionGradedRoutingKey)} bai");

        await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
    }
    catch (JsonException exception)
    {
        Console.Error.WriteLine($"Khong the doc event submission.received: {exception.Message}");
        await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false);
    }
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.AnalyticsQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine(
    $"{StudentInfo.Tag} Analytics.Worker dang nghe {MessagingNames.SubmissionReceivedRoutingKey} + {MessagingNames.SubmissionGradedRoutingKey}.");
await Task.Delay(Timeout.InfiniteTimeSpan);
