// ===== Bai 7 - Phan 5 (BT1): Analytics.Worker - dich vu thu ba dem so bai da nhan va da cham =====
// KHONG sua Grading.Worker hay Notification.Api: chi tao hang doi ben rieng va bind vao cung exchange.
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

// Bind 2 routing key: submission.received & submission.graded
await channel.QueueBindAsync(
    queue: MessagingNames.AnalyticsQueue,
    exchange: MessagingNames.SubmissionEventsExchange,
    routingKey: MessagingNames.SubmissionReceivedRoutingKey);

await channel.QueueBindAsync(
    queue: MessagingNames.AnalyticsQueue,
    exchange: MessagingNames.SubmissionEventsExchange,
    routingKey: MessagingNames.SubmissionGradedRoutingKey);

int receivedCount = 0;
int gradedCount = 0;

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, eventArgs) =>
{
    var json = Encoding.UTF8.GetString(eventArgs.Body.Span);

    if (eventArgs.RoutingKey == MessagingNames.SubmissionReceivedRoutingKey)
    {
        Interlocked.Increment(ref receivedCount);
    }
    else if (eventArgs.RoutingKey == MessagingNames.SubmissionGradedRoutingKey)
    {
        Interlocked.Increment(ref gradedCount);
    }

    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] {eventArgs.RoutingKey}  {json}");
    Console.WriteLine($"{StudentInfo.Tag}   Thong ke: da nhan {receivedCount} bai, da cham {gradedCount} bai");

    await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.AnalyticsQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker dang nghe {MessagingNames.SubmissionReceivedRoutingKey} + {MessagingNames.SubmissionGradedRoutingKey}");
Console.WriteLine($"{StudentInfo.Tag} Queue: {MessagingNames.AnalyticsQueue}");
await Task.Delay(Timeout.InfiniteTimeSpan);
