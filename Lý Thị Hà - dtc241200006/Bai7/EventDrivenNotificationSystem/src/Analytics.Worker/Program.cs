using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

// BT1: Service Analytics.Worker doc lap, subscribe ca submission.received va submission.graded
var hostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";

var factory = new ConnectionFactory
{
    HostName = hostName,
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

Console.WriteLine(
    $"{StudentInfo.Tag} [BT1] Analytics.Worker dang lang nghe '{MessagingNames.AnalyticsQueue}' " +
    $"(bindings: '{MessagingNames.SubmissionReceivedRoutingKey}', '{MessagingNames.SubmissionGradedRoutingKey}'). Nhan Ctrl+C de dung.");

long receivedCount = 0;
long gradedCount = 0;
long totalScore = 0;
var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());

    try
    {
        switch (ea.RoutingKey)
        {
            case MessagingNames.SubmissionReceivedRoutingKey:
            {
                var evt = JsonSerializer.Deserialize<SubmissionReceivedEvent>(rawJson, jsonOptions);
                if (evt is null)
                {
                    await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                    return;
                }

                var r = Interlocked.Increment(ref receivedCount);
                var g = Volatile.Read(ref gradedCount);
                var pending = Math.Max(0, r - g);

                Console.WriteLine(
                    $"{StudentInfo.Tag} [Analytics] Nhan [{ea.RoutingKey}] #{evt.SubmissionId} (sv={evt.StudentId}) | " +
                    $"Thong ke: da nop={r}, da cham={g}, dang cho={pending}");
                break;
            }

            case MessagingNames.SubmissionGradedRoutingKey:
            {
                var evt = JsonSerializer.Deserialize<SubmissionGradedEvent>(rawJson, jsonOptions);
                if (evt is null)
                {
                    await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                    return;
                }

                var g = Interlocked.Increment(ref gradedCount);
                var sum = Interlocked.Add(ref totalScore, evt.Score);
                var r = Volatile.Read(ref receivedCount);
                var avg = (double)sum / g;

                Console.WriteLine(
                    $"{StudentInfo.Tag} [Analytics] Nhan [{ea.RoutingKey}] #{evt.SubmissionId} (sv={evt.StudentId}, score={evt.Score}) | " +
                    $"Thong ke: da nop={r}, da cham={g}, diem TB={avg:F2}");
                break;
            }

            default:
                Console.WriteLine($"{StudentInfo.Tag} [Analytics] Bo qua routing key khong mong doi: {ea.RoutingKey}");
                break;
        }

        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"{StudentInfo.Tag} [Analytics] Loi parse JSON: {ex.Message} -> NACK (requeue=false).");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
    }
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.AnalyticsQueue,
    autoAck: false,
    consumer: consumer);

var stopSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stopSignal.TrySetResult();
};

await stopSignal.Task;
Console.WriteLine($"{StudentInfo.Tag} Analytics.Worker da dung.");
