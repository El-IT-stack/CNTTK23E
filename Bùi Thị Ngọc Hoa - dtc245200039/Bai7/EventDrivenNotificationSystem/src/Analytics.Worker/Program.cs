// ===== Bài 7 – BT1 (cộng điểm): Analytics.Worker – dịch vụ thứ ba đếm số bài đã nhận và đã chấm =====
// Không sửa Grading.Worker và Notification.Api; tự khai báo hàng đợi bền riêng và bind vào exchange sự kiện.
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

// (1) Khai báo cùng topic exchange với Submission.Api và Grading.Worker
await channel.ExchangeDeclareAsync(
    exchange: MessagingNames.SubmissionEventsExchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false);

// (2) Hàng đợi bền riêng cho Analytics.Worker
await channel.QueueDeclareAsync(
    queue: MessagingNames.AnalyticsQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

// (3) Bind hai routing key: submission.received và submission.graded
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

    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] {routingKey}  {json}");
    Console.WriteLine($"{StudentInfo.Tag}   Thong ke: da nhan {receivedCount} bai, da cham {gradedCount} bai");

    await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.AnalyticsQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker dang nghe {MessagingNames.SubmissionReceivedRoutingKey} + {MessagingNames.SubmissionGradedRoutingKey}");
await Task.Delay(Timeout.InfiniteTimeSpan);
