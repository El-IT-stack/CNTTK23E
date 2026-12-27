// See https://aka.ms/new-console-template for more information
using System.Text;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var host = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var factory = new ConnectionFactory
{
    HostName = host,
    ClientProvidedName = $"Analytics.Worker-{StudentInfo.Mssv}"
};
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange,
    ExchangeType.Topic, durable: true, autoDelete: false);
await channel.QueueDeclareAsync(MessagingNames.AnalyticsQueue, durable: true,
    exclusive: false, autoDelete: false, arguments: null);
await channel.QueueBindAsync(MessagingNames.AnalyticsQueue,
    MessagingNames.SubmissionEventsExchange, MessagingNames.SubmissionReceivedRoutingKey);
await channel.QueueBindAsync(MessagingNames.AnalyticsQueue,
    MessagingNames.SubmissionEventsExchange, MessagingNames.SubmissionGradedRoutingKey);

var received = 0;
var graded = 0;
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, eventArgs) =>
{
    var json = Encoding.UTF8.GetString(eventArgs.Body.Span);
    if (eventArgs.RoutingKey == MessagingNames.SubmissionReceivedRoutingKey)
        received++;
    else if (eventArgs.RoutingKey == MessagingNames.SubmissionGradedRoutingKey)
        graded++;
    else
    {
        await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false);
        return;
    }
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] {eventArgs.RoutingKey} {json}");
    Console.WriteLine($"{StudentInfo.Tag}     Thong ke: da nhan {received} bai, da cham {graded} bai");
    await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
};
await channel.BasicConsumeAsync(MessagingNames.AnalyticsQueue, autoAck: false, consumer: consumer);
Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker dang nghe submission.received + submission.graded");
await Task.Delay(Timeout.InfiniteTimeSpan);
