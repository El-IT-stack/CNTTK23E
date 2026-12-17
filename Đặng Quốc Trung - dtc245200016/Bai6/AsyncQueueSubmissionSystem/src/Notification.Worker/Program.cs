using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "NOTIFY";
var rabbitHost = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var receivedCount = 0;

using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    shutdown.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = rabbitHost,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

await using var connection = await factory.CreateConnectionAsync(shutdown.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: shutdown.Token);
await channel.QueueDeclareAsync(
    MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null,
    cancellationToken: shutdown.Token);
await channel.BasicQosAsync(0, 1, false, shutdown.Token);

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, eventArgs) =>
{
    try
    {
        var message = JsonSerializer.Deserialize<GradingJobMessage>(eventArgs.Body.Span);
        if (message is null)
        {
            throw new JsonException("GradingJobMessage rong.");
        }

        if (string.IsNullOrWhiteSpace(message.StudentId) ||
            string.IsNullOrWhiteSpace(message.AnswerText) ||
            message.Priority is < 1 or > 3)
        {
            throw new JsonException("Noi dung GradingJobMessage khong hop le.");
        }

        Console.WriteLine(
            $"[{workerName}] Thong bao da nhan submission {message.SubmissionId}, student={message.StudentId}, priority={message.Priority}.");
        await channel.BasicAckAsync(eventArgs.DeliveryTag, false, shutdown.Token);
        Interlocked.Increment(ref receivedCount);
    }
    catch (JsonException exception)
    {
        Console.Error.WriteLine($"[{workerName}] JSON hong: {exception.Message}. NACK requeue=false.");
        await channel.BasicNackAsync(eventArgs.DeliveryTag, false, false, CancellationToken.None);
    }
};

await channel.BasicConsumeAsync(
    MessagingNames.GradingQueue,
    autoAck: false,
    consumer,
    shutdown.Token);
Console.WriteLine(
    $"[{workerName}] Dang nghe CHUNG queue {MessagingNames.GradingQueue} de thi nghiem BT4.");

try
{
    await Task.Delay(Timeout.InfiniteTimeSpan, shutdown.Token);
}
catch (OperationCanceledException)
{
    // Graceful shutdown requested.
}

Console.WriteLine($"[{workerName}] Tong message da ACK: {receivedCount}.");
