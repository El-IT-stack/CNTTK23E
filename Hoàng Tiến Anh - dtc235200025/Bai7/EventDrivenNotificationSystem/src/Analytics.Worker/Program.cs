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
await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic, true, false);
await channel.QueueDeclareAsync(MessagingNames.AnalyticsQueue, true, false, false);
foreach (var key in new[] { MessagingNames.SubmissionReceivedRoutingKey, MessagingNames.SubmissionGradedRoutingKey })
    await channel.QueueBindAsync(MessagingNames.AnalyticsQueue, MessagingNames.SubmissionEventsExchange, key);
await channel.BasicQosAsync(0, 1, false);
var received = new HashSet<int>();
var graded = new HashSet<int>();
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    var json = Encoding.UTF8.GetString(delivery.Body.Span);
    try
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("SubmissionId", out var property) || !property.TryGetInt32(out var id))
            throw new JsonException("Thieu SubmissionId");
        if (delivery.RoutingKey == MessagingNames.SubmissionReceivedRoutingKey) received.Add(id);
        else if (delivery.RoutingKey == MessagingNames.SubmissionGradedRoutingKey) graded.Add(id);
        Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] {delivery.RoutingKey} {json}");
        Console.WriteLine($"{StudentInfo.Tag}     Thong ke: da nhan {received.Count} bai, da cham {graded.Count} bai");
        await channel.BasicAckAsync(delivery.DeliveryTag, false);
    }
    catch (JsonException ex)
    {
        Console.Error.WriteLine($"JSON khong hop le: {ex.Message}");
        await channel.BasicNackAsync(delivery.DeliveryTag, false, false);
    }
};
await channel.BasicConsumeAsync(MessagingNames.AnalyticsQueue, false, consumer);
Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker dang nghe submission.received + submission.graded");
await Task.Delay(Timeout.InfiniteTimeSpan);
