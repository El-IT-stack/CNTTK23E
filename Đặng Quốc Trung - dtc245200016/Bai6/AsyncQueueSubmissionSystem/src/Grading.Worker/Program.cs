using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var workerRole = (Environment.GetEnvironmentVariable("WORKER_ROLE") ?? "grading")
    .Trim()
    .ToLowerInvariant();
if (workerRole is not ("grading" or "notification"))
{
    throw new InvalidOperationException(
        "WORKER_ROLE chi nhan 'grading' hoac 'notification'.");
}

var isNotificationWorker = workerRole == "notification";
var rabbitHost = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var delaySeconds = ReadPositiveInt("GRADING_DELAY_SECONDS", 2);
var prefetchCount = (ushort)Math.Clamp(ReadPositiveInt("PREFETCH_COUNT", 1), 1, ushort.MaxValue);
var completedCount = 0;
var nackCount = 0;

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
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null,
    cancellationToken: shutdown.Token);
await channel.BasicQosAsync(0, prefetchCount, false, shutdown.Token);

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
            message.Priority is < 1 or > 3)
        {
            throw new JsonException("Noi dung GradingJobMessage khong hop le.");
        }

        if (isNotificationWorker)
        {
            await channel.BasicAckAsync(eventArgs.DeliveryTag, false, shutdown.Token);
            Interlocked.Increment(ref completedCount);
            Console.WriteLine(
                $"[{workerName}] Notification.Worker da nhan va ACK submission {message.SubmissionId}, " +
                $"student={message.StudentId}, priority={message.Priority}. " +
                "Message nay khong den Grading.Worker vi hai consumer dang chia cung mot queue.");
            return;
        }

        if (string.IsNullOrWhiteSpace(message.AnswerText))
        {
            Console.Error.WriteLine(
                $"[{workerName}] LOI PT1 submission {message.SubmissionId}: thieu answerText; " +
                "GIU Unacked=1 (khong ACK/NACK)."
            );
            return;
        }

        var redeliveryText = eventArgs.Redelivered ? " GIAO LAI" : string.Empty;
        Console.WriteLine(
            $"[{workerName}] Nhan submission {message.SubmissionId}, priority={message.Priority}{redeliveryText}");
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds), shutdown.Token);

        var score = Score(message.AnswerText);
        await channel.BasicAckAsync(eventArgs.DeliveryTag, false, shutdown.Token);
        Interlocked.Increment(ref completedCount);
        Console.WriteLine(
            $"[{workerName}] Da cham submission {message.SubmissionId}: score={score}, student={message.StudentId}, priority={message.Priority}");
    }
    catch (JsonException exception)
    {
        Interlocked.Increment(ref nackCount);
        Console.Error.WriteLine($"[{workerName}] JSON hong: {exception.Message}. NACK requeue=false.");
        await channel.BasicNackAsync(eventArgs.DeliveryTag, false, false, CancellationToken.None);
    }
    catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
    {
        Console.WriteLine($"[{workerName}] Dung truoc ACK; message se duoc giao lai.");
    }
    catch (Exception exception)
    {
        Interlocked.Increment(ref nackCount);
        Console.Error.WriteLine($"[{workerName}] Loi tam thoi: {exception.Message}. NACK requeue=true.");
        if (channel.IsOpen)
        {
            await channel.BasicNackAsync(eventArgs.DeliveryTag, false, true, CancellationToken.None);
        }
    }
};

await channel.BasicConsumeAsync(
    MessagingNames.GradingQueue,
    autoAck: false,
    consumer,
    shutdown.Token);

Console.WriteLine(
    $"[{workerName}] role={workerRole}; dang nghe CHUNG queue {MessagingNames.GradingQueue}; " +
    $"delay={delaySeconds}s; prefetch={prefetchCount}. Ctrl+C de dung.");

try
{
    await Task.Delay(Timeout.InfiniteTimeSpan, shutdown.Token);
}
catch (OperationCanceledException)
{
    // Graceful shutdown requested.
}

var completedLabel = isNotificationWorker ? "da thong bao" : "da cham";
Console.WriteLine($"[{workerName}] Thong ke: {completedLabel}={completedCount}, NACK={nackCount}.");

static int Score(string answerText)
{
    var length = answerText.Trim().Length;
    return length switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _ => 3
    };
}

static int ReadPositiveInt(string variableName, int defaultValue) =>
    int.TryParse(Environment.GetEnvironmentVariable(variableName), out var parsed) && parsed >= 0
        ? parsed
        : defaultValue;
