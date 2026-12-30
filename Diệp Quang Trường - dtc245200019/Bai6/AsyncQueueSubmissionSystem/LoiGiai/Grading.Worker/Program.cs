using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

Console.OutputEncoding = Encoding.UTF8;

var rabbitMqHostName = Environment.GetEnvironmentVariable("RabbitMq__HostName")
    ?? Environment.GetEnvironmentVariable("RabbitMQ__HostName")
    ?? Environment.GetEnvironmentVariable("RabbitMQ:HostName")
    ?? "localhost";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var d) && d > 0 ? d : 2;
var prefetchCount = ushort.TryParse(Environment.GetEnvironmentVariable("PREFETCH_COUNT"), out var p) && p > 0 ? p : (ushort)1;
var apiBaseUrl = Environment.GetEnvironmentVariable("API_BASE_URL");

var factory = new ConnectionFactory
{
    HostName = rabbitMqHostName,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

await using var connection = await factory.CreateConnectionAsync($"LoiGiai-Grading.Worker-{workerName}");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

// PrefetchCount = 1 giup chia cong bang giua nhieu worker (BT2: 3 worker chia 10 bai -> 3/3/4)
await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: prefetchCount, global: false);

using var httpClient = !string.IsNullOrWhiteSpace(apiBaseUrl)
    ? new HttpClient { BaseAddress = new Uri(apiBaseUrl), Timeout = TimeSpan.FromSeconds(3) }
    : null;

Console.WriteLine($"LoiGiai Grading.Worker [{workerName}] dang nghe '{MessagingNames.GradingQueue}' (Prefetch={prefetchCount}, Delay={delaySeconds}s)");

var totalDone = 0;

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var json = Encoding.UTF8.GetString(ea.Body.Span);
    GradingJobMessage? job = null;
    try
    {
        job = JsonSerializer.Deserialize<GradingJobMessage>(json);
    }
    catch (JsonException)
    {
    }

    if (job is null || string.IsNullOrWhiteSpace(job.AnswerText))
    {
        Console.WriteLine($"[{workerName}] Thong diep hong -> nack requeue=false: {json}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    var actualDelay = job.Priority >= 3 && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"))
        ? 1
        : delaySeconds;

    var redeliverNote = ea.Redelivered ? " GIAO LAI," : string.Empty;
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Nhan #{job.SubmissionId} (priority={job.Priority}){redeliverNote} cham {actualDelay}s...");

    await Task.Delay(TimeSpan.FromSeconds(actualDelay));

    var score = Grade(job.AnswerText);
    var feedback = score >= 8
        ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
        : "Bai nop can bo sung lap luan va vi du cu the hon.";

    // Slide 63: neu co API_BASE_URL va API tat khi bao ket qua -> nack requeue=true de thu lai
    if (httpClient is not null)
    {
        try
        {
            var resp = await httpClient.PutAsJsonAsync(
                $"/api/submissions/{job.SubmissionId}/result",
                new SubmissionResultUpdate(job.SubmissionId, score, feedback, workerName));
            if (!resp.IsSuccessStatusCode && (int)resp.StatusCode >= 500)
            {
                Console.WriteLine($"[{workerName}] API bao loi {(int)resp.StatusCode} -> nack requeue=true");
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                return;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[{workerName}] Khong goi duoc API ({ex.Message}) -> nack requeue=true");
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
            return;
        }
    }

    var count = Interlocked.Increment(ref totalDone);
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority} (tong {count})");
    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

using var stopCts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stopCts.Cancel();
};

try
{
    await Task.Delay(Timeout.InfiniteTimeSpan, stopCts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine($"[{workerName}] Da dung. Tong so bai da cham: {totalDone}");
}

static int Grade(string answerText)
{
    var len = answerText.Trim().Length;
    return len switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _     => 3
    };
}
