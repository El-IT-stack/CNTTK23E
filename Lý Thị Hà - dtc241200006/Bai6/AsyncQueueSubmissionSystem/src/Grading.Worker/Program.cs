using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var parsedDelay) && parsedDelay >= 0
    ? parsedDelay
    : 2;
var apiBaseUrl = Environment.GetEnvironmentVariable("API_BASE_URL")?.TrimEnd('/');

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = hostName,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

Console.WriteLine($"[{workerName}] Dang ket noi RabbitMQ tai '{hostName}'...");
await using var connection = await factory.CreateConnectionAsync(cts.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: cts.Token);

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null,
    cancellationToken: cts.Token);

// Prefetch = 1: moi worker chi giu toi da 1 bai chua ACK -> chia deu viec khi chay nhieu worker (BT2)
await channel.BasicQosAsync(
    prefetchSize: 0,
    prefetchCount: 1,
    global: false,
    cancellationToken: cts.Token);

using var httpClient = !string.IsNullOrWhiteSpace(apiBaseUrl) ? new HttpClient() : null;
var done = 0;
var nacks = 0;

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());

    GradingJobMessage? job;
    try
    {
        job = JsonSerializer.Deserialize<GradingJobMessage>(rawJson);
        if (job is null || job.SubmissionId <= 0 || string.IsNullOrWhiteSpace(job.AnswerText))
        {
            throw new JsonException("GradingJobMessage khong hop le hoac thieu answerText.");
        }
    }
    catch (JsonException ex)
    {
        Interlocked.Increment(ref nacks);
        Console.WriteLine($"[{workerName}] JSON hong (deliveryTag={ea.DeliveryTag}): {ex.Message} -> NACK (requeue=false).");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    var redeliveredTag = ea.Redelivered ? " (GIAO LAI)" : string.Empty;
    Console.WriteLine(
        $"[{workerName}] Nhan submission #{job.SubmissionId} | sv={job.StudentId} | assignment={job.AssignmentId} | priority={job.Priority}{redeliveredTag} -> dang cham ({delaySeconds}s)...");

    try
    {
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cts.Token);

        var score = GradeAnswer(job.AnswerText);

        // Tuy chon (Slide 55 / 63): neu bat API_BASE_URL thi goi PUT cap nhat trang thai ve Submission.Api
        if (httpClient is not null && !string.IsNullOrWhiteSpace(apiBaseUrl))
        {
            try
            {
                var callbackUrl = $"{apiBaseUrl}/api/submissions/{job.SubmissionId}/result";
                var resp = await httpClient.PutAsJsonAsync(
                    callbackUrl,
                    new UpdateSubmissionResultRequest(score, workerName),
                    cts.Token);

                if (!resp.IsSuccessStatusCode)
                {
                    Console.WriteLine($"[{workerName}] Canh bao: PUT {callbackUrl} tra {(int)resp.StatusCode}.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{workerName}] Canh bao: khong goi duoc callback API ({ex.Message}).");
            }
        }

        // CHI gui ACK SAU KHI cham xong
        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);

        var totalDone = Interlocked.Increment(ref done);
        Console.WriteLine(
            $"[{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority} -> ACK (tong={totalDone}).");
    }
    catch (OperationCanceledException)
    {
        Console.WriteLine(
            $"[{workerName}] Bi tat giua chung khi dang cham submission #{job.SubmissionId} (CHUA ACK -> RabbitMQ se tra ve Ready va giao lai).");
    }
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer,
    cancellationToken: cts.Token);

Console.WriteLine(
    $"[{workerName}] Dang lang nghe '{MessagingNames.GradingQueue}' (prefetch=1, delay={delaySeconds}s, callback={(apiBaseUrl ?? "tat")}). Nhan Ctrl+C de dung.");

try
{
    await Task.Delay(Timeout.Infinite, cts.Token);
}
catch (OperationCanceledException)
{
    // Dung worker
}

Console.WriteLine($"[{workerName}] Da dung. Tong ket: da cham={done}, nack={nacks}.");

static int GradeAnswer(string answerText)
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
