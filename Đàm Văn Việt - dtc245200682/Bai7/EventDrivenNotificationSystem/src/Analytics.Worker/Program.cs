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
await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange,
    ExchangeType.Topic, durable: true, autoDelete: false);
await channel.QueueDeclareAsync(MessagingNames.AnalyticsQueue, true, false, false);
await channel.QueueBindAsync(MessagingNames.AnalyticsQueue,
    MessagingNames.SubmissionEventsExchange, "submission.*");
var received = new HashSet<int>();
var graded = new HashSet<int>();
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, message) =>
{
    var json = Encoding.UTF8.GetString(message.Body.Span);
    try
    {
        using var doc = JsonDocument.Parse(json);
        var id = doc.RootElement.GetProperty("SubmissionId").GetInt32();
        if (message.RoutingKey == MessagingNames.SubmissionReceivedRoutingKey) received.Add(id);
        if (message.RoutingKey == MessagingNames.SubmissionGradedRoutingKey) graded.Add(id);
        Console.WriteLine($"{StudentInfo.Tag} {message.RoutingKey} {json}");
        Console.WriteLine($"{StudentInfo.Tag} Thong ke: da nhan {received.Count} bai, da cham {graded.Count} bai");
        await channel.BasicAckAsync(message.DeliveryTag, false);
    }
    catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
    {
        Console.WriteLine($"{StudentInfo.Tag} Su kien loi: {ex.Message}");
        await channel.BasicNackAsync(message.DeliveryTag, false, false);
    }
};
await channel.BasicConsumeAsync(MessagingNames.AnalyticsQueue, false, consumer);
Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker dang nghe submission.received + submission.graded");
await Task.Delay(Timeout.InfiniteTimeSpan);
