using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using static EduSubmit.Contracts.MessagingNames;

var factory = new ConnectionFactory {
    HostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost",
    ClientProvidedName = $"Analytics.Worker-{StudentInfo.Mssv}"
};
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(SubmissionEventsExchange, ExchangeType.Topic, true, false);
await channel.QueueDeclareAsync(AnalyticsQueue, true, false, false);
foreach (var key in new[] { SubmissionReceivedRoutingKey, SubmissionGradedRoutingKey })
    await channel.QueueBindAsync(AnalyticsQueue, SubmissionEventsExchange, key);
await channel.BasicQosAsync(0, 1, false);
var consumer = new AsyncEventingBasicConsumer(channel);
int received = 0, graded = 0;
consumer.ReceivedAsync += async (_, delivery) =>
{
    if (delivery.RoutingKey == SubmissionReceivedRoutingKey) received++;
    else if (delivery.RoutingKey == SubmissionGradedRoutingKey) graded++;
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] {delivery.RoutingKey} {Encoding.UTF8.GetString(delivery.Body.Span)}");
    Console.WriteLine($"{StudentInfo.Tag} Thong ke: da nhan {received} bai, da cham {graded} bai");
    await channel.BasicAckAsync(delivery.DeliveryTag, false);
};
await channel.BasicConsumeAsync(AnalyticsQueue, false, consumer);
Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker dang nghe submission.received + submission.graded");
await Task.Delay(Timeout.Infinite);
