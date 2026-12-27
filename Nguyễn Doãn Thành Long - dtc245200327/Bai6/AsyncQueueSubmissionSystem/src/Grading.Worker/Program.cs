using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

static string? GetOption(string[] arguments, string flag)
{
    for (var i = 0; i < arguments.Length; i++)
    {
        if (arguments[i].Equals(flag, StringComparison.OrdinalIgnoreCase) && i + 1 < arguments.Length)
        {
            return arguments[i + 1];
        }

        if (arguments[i].StartsWith(flag + "=", StringComparison.OrdinalIgnoreCase))
        {
            return arguments[i][(flag.Length + 1)..];
        }
    }

    return null;
}

static int Grade(string answerText) => answerText.Trim().Length switch
{
    >= 80 => 10,
    >= 40 => 8,
    >= 12 => 6,
    _ => 3
};

var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName")
    ?? Environment.GetEnvironmentVariable("RABBITMQ__HOSTNAME")
    ?? "localhost";

var workerName = (GetOption(args, "--name")
    ?? Environment.GetEnvironmentVariable("WORKER_NAME")
    ?? "W1").Trim();
if (string.IsNullOrEmpty(workerName))
{
    workerName = "W1";
}

var delaySeconds = 2;
var delayEnv = GetOption(args, "--delay") ?? Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS");
if (int.TryParse(delayEnv, out var parsedDelay) && parsedDelay >= 0)
{
    delaySeconds = parsedDelay;
}

ushort prefetchCount = 1;
var prefetchEnv = GetOption(args, "--prefetch") ?? Environment.GetEnvironmentVariable("PREFETCH_COUNT");
if (ushort.TryParse(prefetchEnv, out var parsedPrefetch))
{
    prefetchCount = parsedPrefetch;
}

using var stoppingCts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stoppingCts.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = hostName,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

await using var connection = await factory.CreateConnectionAsync($"Grading.Worker-{workerName}");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: prefetchCount, global: false);

var totalDone = 0;
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    if (stoppingCts.IsCancellationRequested)
    {
        return;
    }

    var rawBody = Encoding.UTF8.GetString(ea.Body.Span);
    GradingJobMessage? job = null;
    try
    {
        job = JsonSerializer.Deserialize<GradingJobMessage>(rawBody);
    }
    catch (JsonException)
    {
        job = null;
    }

    if (job is null || string.IsNullOrWhiteSpace(job.StudentId) || string.IsNullOrWhiteSpace(job.AnswerText))
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Thong diep hong hoac thieu du lieu, tu choi (nack, requeue=false): {rawBody}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    try
    {
        var redeliveryTag = ea.Redelivered ? " GIAO LAI" : string.Empty;
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Nhan #{job.SubmissionId} (priority={job.Priority}){redeliveryTag}, cham {delaySeconds}s...");

        if (delaySeconds > 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingCts.Token);
        }

        var score = Grade(job.AnswerText);
        var done = Interlocked.Increment(ref totalDone);
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority} (tong {done})");
        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
    }
    catch (OperationCanceledException)
    {
        // Worker dang dung: khong ack de RabbitMQ tra thong diep ve hang doi.
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Loi xu ly #{job.SubmissionId}: {ex.Message}");
        if (!stoppingCts.IsCancellationRequested && channel.IsOpen)
        {
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
        }
    }
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"[{workerName}] Dang lang nghe hang doi '{MessagingNames.GradingQueue}' (Host={hostName}, Delay={delaySeconds}s, Prefetch={prefetchCount}).");
Console.WriteLine("Nhan Ctrl+C de dung worker.");

try
{
    await Task.Delay(Timeout.InfiniteTimeSpan, stoppingCts.Token);
}
catch (OperationCanceledException)
{
    // Expected during Ctrl+C shutdown.
}

if (channel.IsOpen)
{
    await channel.CloseAsync();
}

Console.WriteLine($"[{workerName}] Dung worker: {Volatile.Read(ref totalDone)} viec xong.");
