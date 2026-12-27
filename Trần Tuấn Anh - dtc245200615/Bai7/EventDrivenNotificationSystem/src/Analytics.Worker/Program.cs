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
await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic, durable: true, autoDelete: false);
await channel.QueueDeclareAsync(MessagingNames.AnalyticsQueue, durable: true, exclusive: false, autoDelete: false);
await channel.QueueBindAsync(MessagingNames.AnalyticsQueue, MessagingNames.SubmissionEventsExchange, "submission.*");
var receivedCount = 0;
var gradedCount = 0;
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    var json = Encoding.UTF8.GetString(delivery.Body.Span);
    using var document = JsonDocument.Parse(json);
    if (delivery.RoutingKey == MessagingNames.SubmissionReceivedRoutingKey) receivedCount++;
    else if (delivery.RoutingKey == MessagingNames.SubmissionGradedRoutingKey) gradedCount++;
    else { await channel.BasicNackAsync(delivery.DeliveryTag, false, false); return; }
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] {delivery.RoutingKey} {json}");
    Console.WriteLine($"{StudentInfo.Tag}     Thong ke: da nhan {receivedCount} bai, da cham {gradedCount} bai");
    await channel.BasicAckAsync(delivery.DeliveryTag, false);
};
await channel.BasicConsumeAsync(MessagingNames.AnalyticsQueue, autoAck: false, consumer);
Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker dang nghe submission.received + submission.graded");
await Task.Delay(Timeout.InfiniteTimeSpan);
