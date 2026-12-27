using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

Console.OutputEncoding = Encoding.UTF8;

// BT1: Analytics.Worker thống kê số bài đã nhận (submission.received) và số bài đã chấm (submission.graded)
// Không sửa đổi Grading.Worker hay Notification.Api – tận dụng kiến trúc Event-Driven Pub/Sub!
var hostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
var userName = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "guest";
var password = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? "guest";
var clientName = StudentInfo.ClientName("Analytics.Worker");

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Console.WriteLine($"[{clientName}] Dang dung an toan...");
    cts.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = hostName,
    UserName = userName,
    Password = password,
    ClientProvidedName = clientName
};

await using var connection = await factory.CreateConnectionAsync(cts.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: cts.Token);

await channel.ExchangeDeclareAsync(
    exchange: MessagingNames.SubmissionEventsExchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false,
    cancellationToken: cts.Token);

await channel.QueueDeclareAsync(
    queue: MessagingNames.AnalyticsQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null,
    cancellationToken: cts.Token);

// Bind CẢ HAI sự kiện: submission.received và submission.graded
await channel.QueueBindAsync(
    queue: MessagingNames.AnalyticsQueue,
    exchange: MessagingNames.SubmissionEventsExchange,
    routingKey: MessagingNames.SubmissionReceivedRoutingKey,
    arguments: null,
    cancellationToken: cts.Token);

await channel.QueueBindAsync(
    queue: MessagingNames.AnalyticsQueue,
    exchange: MessagingNames.SubmissionEventsExchange,
    routingKey: MessagingNames.SubmissionGradedRoutingKey,
    arguments: null,
    cancellationToken: cts.Token);

await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: cts.Token);

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    PropertyNameCaseInsensitive = true
};

var receivedTotal = 0;
var gradedTotal = 0;

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());
    try
    {
        if (ea.RoutingKey == MessagingNames.SubmissionReceivedRoutingKey)
        {
            var evt = JsonSerializer.Deserialize<SubmissionReceivedEvent>(rawJson, jsonOptions)!;
            var rCount = Interlocked.Increment(ref receivedTotal);
            Console.WriteLine(
                $"[{clientName}] [submission.received] EventId={evt.EventId} | #{evt.SubmissionId} | SV={evt.StudentId} | Tong nhan={rCount}, Tong da cham={Volatile.Read(ref gradedTotal)}");
        }
        else if (ea.RoutingKey == MessagingNames.SubmissionGradedRoutingKey)
        {
            var evt = JsonSerializer.Deserialize<SubmissionGradedEvent>(rawJson, jsonOptions)!;
            var gCount = Interlocked.Increment(ref gradedTotal);
            Console.WriteLine(
                $"[{clientName}] [submission.graded]   EventId={evt.EventId} | #{evt.SubmissionId} | SV={evt.StudentId} | Score={evt.Score}/10 | Tong nhan={Volatile.Read(ref receivedTotal)}, Tong da cham={gCount}");
        }
        else
        {
            Console.WriteLine($"[{clientName}] Nhan su kien khac [{ea.RoutingKey}]: {rawJson}");
        }

        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"[{clientName}] [NACK requeue=false] JSON loi: {ex.Message}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
    }
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.AnalyticsQueue,
    autoAck: false,
    consumer: consumer,
    cancellationToken: cts.Token);

Console.WriteLine(
    $"[{clientName}] Dang thong ke tren queue '{MessagingNames.AnalyticsQueue}' (bind '{MessagingNames.SubmissionReceivedRoutingKey}' & '{MessagingNames.SubmissionGradedRoutingKey}'). Nhan Ctrl+C de dung.");

try { await Task.Delay(Timeout.Infinite, cts.Token); } catch (OperationCanceledException) { }
