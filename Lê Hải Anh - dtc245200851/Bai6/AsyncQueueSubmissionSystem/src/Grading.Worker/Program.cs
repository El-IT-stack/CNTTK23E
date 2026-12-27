using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var delayText = Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS") ?? "2";
if (!double.TryParse(delayText, System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out var delay) || !double.IsFinite(delay) || delay < 0)
    throw new ArgumentException("GRADING_DELAY_SECONDS phai la so khong am.");

using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Cancel(); };
var factory = new ConnectionFactory
{
    HostName = hostName, AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};
await using var connection = await factory.CreateConnectionAsync($"Grading.Worker-{workerName}", shutdown.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: shutdown.Token);
await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true,
    exclusive: false, autoDelete: false, arguments: null, cancellationToken: shutdown.Token);
await channel.BasicQosAsync(0, 1, false, shutdown.Token);
channel.CallbackExceptionAsync += (_, error) =>
{
    // A failed consumer callback has not acknowledged its delivery.
    Console.Error.WriteLine($"[{workerName}] Worker loi: {error.Exception}");
    return Task.CompletedTask;
};
var done = 0;
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    GradingJobMessage? job;
    try { job = JsonSerializer.Deserialize<GradingJobMessage>(delivery.Body.Span); }
    catch (JsonException) { job = null; }
    if (job is null || string.IsNullOrWhiteSpace(job.StudentId)
        || job.Priority is < 1 or > 3)
    {
        await channel.BasicNackAsync(delivery.DeliveryTag, false, false, shutdown.Token);
        Console.WriteLine($"[{workerName}] Thong diep hong -> nack requeue=false");
        return;
    }
    try
    {
        Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] [{workerName}] Nhan #{job.SubmissionId} (priority={job.Priority}) {(delivery.Redelivered ? "GIAO LAI" : "")}, cham {delay}s...");
        await Task.Delay(TimeSpan.FromSeconds(delay), shutdown.Token);
        // PT1 intentionally demonstrates the baseline null failure before ACK.
        // The proposed fix is to reject missing answerText at the API boundary.
        var score = job.AnswerText!.Trim().Length switch
        {
            >= 80 => 10, >= 40 => 8, >= 12 => 6, _ => 3
        };
        Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] [{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority}");
        await channel.BasicAckAsync(delivery.DeliveryTag, false, shutdown.Token);
        done++;
        Console.WriteLine($"[{workerName}] ACK #{job.SubmissionId}, tong {done}");
    }
    catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
    {
        // Channel disposal returns unfinished deliveries to RabbitMQ.
    }
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false,
    consumer: consumer, cancellationToken: shutdown.Token);
Console.WriteLine($"[{workerName}] Grading.Worker dang lang nghe hang doi {MessagingNames.GradingQueue}. Prefetch=1. Ctrl+C de dung.");
try { await Task.Delay(Timeout.InfiniteTimeSpan, shutdown.Token); }
catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
Console.WriteLine($"[{workerName}] Dung worker. Tong da cham va ACK: {done}");
