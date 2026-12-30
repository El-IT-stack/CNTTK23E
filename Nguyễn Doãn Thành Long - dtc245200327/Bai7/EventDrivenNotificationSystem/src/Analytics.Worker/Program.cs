// ===== Bài 7 – BT1: Analytics.Worker = SUBSCRIBER THỨ BA =====
// Đếm số bài đã nhận (submission.received) và đã chấm (submission.graded).
// KHÔNG sửa Grading.Worker hay Notification.Api: chỉ thêm một hàng đợi riêng bind vào cùng exchange.
// Chạy: dotnet run --project src/Analytics.Worker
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

// (1) cùng exchange sự kiện
await channel.ExchangeDeclareAsync(
    exchange: MessagingNames.SubmissionEventsExchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false);

// (2) hàng đợi RIÊNG, BỀN của Analytics
await channel.QueueDeclareAsync(
    queue: MessagingNames.AnalyticsQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

// (3) bind HAI lần: submission.received và submission.graded
foreach (var routingKey in new[] { MessagingNames.SubmissionReceivedRoutingKey, MessagingNames.SubmissionGradedRoutingKey })
{
    await channel.QueueBindAsync(
        queue: MessagingNames.AnalyticsQueue,
        exchange: MessagingNames.SubmissionEventsExchange,
        routingKey: routingKey,
        arguments: null);
}

var receivedCount = 0;
var gradedCount = 0;

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, eventArgs) =>
{
    var json = Encoding.UTF8.GetString(eventArgs.Body.Span);

    switch (eventArgs.RoutingKey)
    {
        case MessagingNames.SubmissionReceivedRoutingKey:
            receivedCount++;
            break;
        case MessagingNames.SubmissionGradedRoutingKey:
            gradedCount++;
            break;
        default:
            await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false);
            return;
    }

    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] {eventArgs.RoutingKey,-20} {json}");
    Console.WriteLine($"{StudentInfo.Tag}     Thong ke: da nhan {receivedCount} bai, da cham {gradedCount} bai");

    await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.AnalyticsQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker dang nghe {MessagingNames.SubmissionReceivedRoutingKey} + {MessagingNames.SubmissionGradedRoutingKey}");
Console.WriteLine($"{StudentInfo.Tag} Nhan Ctrl+C de dung.");
await Task.Delay(Timeout.InfiniteTimeSpan);
