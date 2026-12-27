using System.Text;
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

var receivedCount = 0;
var gradedCount = 0;

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, eventArgs) =>
{
    var json = Encoding.UTF8.GetString(eventArgs.Body.Span);
    var routingKey = eventArgs.RoutingKey;

    if (routingKey == MessagingNames.SubmissionReceivedRoutingKey)
    {
        Interlocked.Increment(ref receivedCount);
    }
    else if (routingKey == MessagingNames.SubmissionGradedRoutingKey)
    {
        Interlocked.Increment(ref gradedCount);
    }

    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] {routingKey} {json}");
    Console.WriteLine($"{StudentInfo.Tag} Thong ke: da nhan {receivedCount} bai, da cham {gradedCount} bai");

    await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.AnalyticsQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker dang nghe submission.received + submission.graded");
await Task.Delay(Timeout.InfiniteTimeSpan);