using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var port = int.TryParse(Environment.GetEnvironmentVariable("RabbitMQ__Port"), out var envPort) ? envPort : 5673;
var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

var receivedCount = 0;
var gradedCount = 0;

var factory = new ConnectionFactory
{
    HostName = hostName,
    Port = port,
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
    autoDelete: false);

await channel.QueueBindAsync(
    queue: MessagingNames.AnalyticsQueue,
    exchange: MessagingNames.SubmissionEventsExchange,
    routingKey: MessagingNames.SubmissionReceivedRoutingKey);

await channel.QueueBindAsync(
    queue: MessagingNames.AnalyticsQueue,
    exchange: MessagingNames.SubmissionEventsExchange,
    routingKey: MessagingNames.SubmissionGradedRoutingKey);

Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker da san sang | Queue: {MessagingNames.AnalyticsQueue}");
Console.WriteLine($"{StudentInfo.Tag} Bindings: {MessagingNames.SubmissionReceivedRoutingKey}, {MessagingNames.SubmissionGradedRoutingKey}");

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var json = Encoding.UTF8.GetString(ea.Body.ToArray());

    try
    {
        if (ea.RoutingKey == MessagingNames.SubmissionReceivedRoutingKey)
        {
            var evt = JsonSerializer.Deserialize<SubmissionReceivedEvent>(json, jsonOptions);
            if (evt is null)
            {
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            var totalReceived = Interlocked.Increment(ref receivedCount);
            var totalGraded = Volatile.Read(ref gradedCount);
            Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] [{ea.RoutingKey}] #{evt.SubmissionId} -> da nhan {totalReceived} bai, da cham {totalGraded} bai");
        }
        else if (ea.RoutingKey == MessagingNames.SubmissionGradedRoutingKey)
        {
            var evt = JsonSerializer.Deserialize<SubmissionGradedEvent>(json, jsonOptions);
            if (evt is null)
            {
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            var totalGraded = Interlocked.Increment(ref gradedCount);
            var totalReceived = Volatile.Read(ref receivedCount);
            Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] [{ea.RoutingKey}] #{evt.SubmissionId} ({evt.Score}/10) -> da nhan {totalReceived} bai, da cham {totalGraded} bai");
        }
        else
        {
            Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Bo qua routing key khong mong doi: {ea.RoutingKey}");
        }

        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Loi JSON su kien analytics: {ex.Message}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
    }
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.AnalyticsQueue,
    autoAck: false,
    consumer: consumer);

var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    tcs.TrySetResult();
};

await tcs.Task;
