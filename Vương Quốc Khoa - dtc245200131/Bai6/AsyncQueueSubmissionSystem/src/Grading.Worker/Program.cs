using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var rabbitMqHostName = Environment.GetEnvironmentVariable("RabbitMq__HostName")
    ?? Environment.GetEnvironmentVariable("RabbitMQ__HostName")
    ?? "localhost";

var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var parsedDelay) && parsedDelay > 0
    ? parsedDelay
    : 2;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = rabbitMqHostName,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

await using var connection = await factory.CreateConnectionAsync($"Grading.Worker-{workerName}", cts.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: cts.Token);

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null,
    cancellationToken: cts.Token);

// Đặt prefetchCount = 1 để khi chạy nhiều worker (BT2: W1/W2/W3), RabbitMQ chia đều theo tốc độ thật
await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: cts.Token);

var processedCount = 0;
var consumer = new AsyncEventingBasicConsumer(channel);

consumer.ReceivedAsync += async (_, ea) =>
{
    var json = Encoding.UTF8.GetString(ea.Body.Span);
    GradingJobMessage? job;

    try
    {
        job = JsonSerializer.Deserialize<GradingJobMessage>(json);
    }
    catch (JsonException)
    {
        job = null;
    }

    if (job is null)
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Thong diep JSON hong -> nack(requeue=false): {json}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    var redeliveredTag = ea.Redelivered ? " GIAO LAI" : string.Empty;
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Nhan #{job.SubmissionId} (priority={job.Priority}){redeliveredTag}, cham {delaySeconds}s...");

    try
    {
        // PT1 (Slide 59): Nếu answerText null -> ném NullReferenceException trước lúc ACK -> Unacked = 1
        var score = Grade(job.AnswerText);
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cts.Token);

        var total = Interlocked.Increment(ref processedCount);
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority} (tong {total})");

        // Chấm xong mới ACK (Slide 53)
        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
    }
    catch (OperationCanceledException)
    {
        // Worker tắt giữa chừng trước khi ACK -> broker tự trả về Ready để giao lại
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] LOI cham submission {job.SubmissionId}: {ex.GetType().Name}: {ex.Message} (chua ACK -> RabbitMQ giu Unacked=1)");
    }
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer,
    cancellationToken: cts.Token);

Console.WriteLine($"Grading.Worker [{workerName}] dang lang nghe hang doi {MessagingNames.GradingQueue} (delay={delaySeconds}s).");
Console.WriteLine("Nhan Ctrl+C de dung worker.");

try
{
    await Task.Delay(Timeout.Infinite, cts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine($"[{workerName}] Da dung worker. Tong da cham: {processedCount} bai.");
}

static int Grade(string answerText)
{
    var normalized = answerText.Trim();
    return normalized.Length switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _ => 3
    };
}
