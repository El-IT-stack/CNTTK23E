using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var factory = new ConnectionFactory
{
    HostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost",
    ClientProvidedName = $"Analytics.Worker-{StudentInfo.Mssv}"
};
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic, durable: true);
await channel.QueueDeclareAsync(MessagingNames.AnalyticsQueue, durable: true, exclusive: false, autoDelete: false);
await channel.QueueBindAsync(MessagingNames.AnalyticsQueue, MessagingNames.SubmissionEventsExchange,
    MessagingNames.SubmissionReceivedRoutingKey);
await channel.QueueBindAsync(MessagingNames.AnalyticsQueue, MessagingNames.SubmissionEventsExchange,
    MessagingNames.SubmissionGradedRoutingKey);
int received = 0, graded = 0;
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, args) =>
{
    if (args.RoutingKey == MessagingNames.SubmissionReceivedRoutingKey) received++;
    if (args.RoutingKey == MessagingNames.SubmissionGradedRoutingKey) graded++;
    using var json = JsonDocument.Parse(Encoding.UTF8.GetString(args.Body.Span));
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] {args.RoutingKey} {json.RootElement}");
    Console.WriteLine($"{StudentInfo.Tag} Thong ke: da nhan {received} bai, da cham {graded} bai");
    await channel.BasicAckAsync(args.DeliveryTag, multiple: false);
};
await channel.BasicConsumeAsync(MessagingNames.AnalyticsQueue, autoAck: false, consumer: consumer);
Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker dang nghe submission.received + submission.graded");
await Task.Delay(Timeout.InfiniteTimeSpan);
