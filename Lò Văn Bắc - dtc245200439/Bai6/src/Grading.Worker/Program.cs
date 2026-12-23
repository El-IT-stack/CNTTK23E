using System.Text;
using System.Text.Json;
using System.Net.Http.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var rabbitMqHostName =
    Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var workerName =
    Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var delaySeconds =
    int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var parsedDelay)
        ? parsedDelay
        : 2;
var apiBaseUrl =
    Environment.GetEnvironmentVariable("API_BASE_URL")?.TrimEnd('/')
    ?? "http://localhost:5000";

var factory = new ConnectionFactory
{
    HostName = rabbitMqHostName,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

await using var connection =
    await factory.CreateConnectionAsync($"Grading.Worker-{workerName}");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

await channel.BasicQosAsync(
    prefetchSize: 0,
    prefetchCount: 1,
    global: false);

var consumer = new AsyncEventingBasicConsumer(channel);
using var httpClient = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };
var processed = 0;
var nacks = 0;

consumer.ReceivedAsync += async (_, ea) =>
{
    try
    {
        var json = Encoding.UTF8.GetString(ea.Body.Span);
        var job = JsonSerializer.Deserialize<GradingJobMessage>(json);
        if (job is null)
        {
            nacks++;
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
            Console.WriteLine($"[{workerName}] Thong diep hong - nack requeue=false");
            return;
        }

        var redelivered = ea.Redelivered ? " GIAO LAI" : string.Empty;
        var gradeDelay = job.Priority >= 3
            ? 1
            : delaySeconds;

        Console.WriteLine(
            $"[{workerName}] Nhan #{job.SubmissionId} " +
            $"(priority={job.Priority}){redelivered}, cham {gradeDelay}s...");

        await Task.Delay(TimeSpan.FromSeconds(gradeDelay));
        var score = Grade(job.AnswerText);
        var result = new SubmissionResultRequest(job.SubmissionId, score, workerName);
        var response = await httpClient.PutAsJsonAsync(
            $"/api/submissions/{job.SubmissionId}/result",
            result);

        if (!response.IsSuccessStatusCode)
        {
            nacks++;
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
            Console.WriteLine(
                $"[{workerName}] Khong bao duoc API ket qua - nack requeue=true");
            return;
        }

        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
        processed++;
        Console.WriteLine(
            $"[{workerName}] Da cham submission {job.SubmissionId}: " +
            $"score={score}, student={job.StudentId}");
    }
    catch (Exception exception)
    {
        nacks++;
        Console.WriteLine($"[{workerName}] Loi tam thoi: {exception.Message}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
    }
};

await channel.BasicConsumeAsync(
    MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine(
    $"[{workerName}] Grading.Worker dang lang nghe hang doi " +
    $"{MessagingNames.GradingQueue}. Nhan Ctrl+C de dung.");

await Task.Delay(Timeout.InfiniteTimeSpan);

static int Grade(string answerText)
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
