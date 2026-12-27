using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? $"W{Environment.ProcessId}";
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var configuredDelay)
    ? Math.Clamp(configuredDelay, 0, 3600)
    : 2;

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
await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

var done = 0;
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var json = Encoding.UTF8.GetString(ea.Body.Span);
    GradingJobMessage? job;

    try
    {
        job = JsonSerializer.Deserialize<GradingJobMessage>(json);
    }
    catch (JsonException exception)
    {
        Console.Error.WriteLine($"[{workerName}] JSON hong, nack requeue=false: {exception.Message}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    if (job is null || string.IsNullOrWhiteSpace(job.StudentId))
    {
        Console.Error.WriteLine($"[{workerName}] Thong diep khong hop le, nack requeue=false: {json}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    if (string.IsNullOrWhiteSpace(job.AnswerText))
    {
        // PT1 deliberately demonstrates a consumer failure before ACK/NACK.
        // Leave the delivery unacknowledged so RabbitMQ shows Unacked = 1.
        Console.Error.WriteLine($"[{workerName}] LOI cham bai #{job.SubmissionId}: answerText bi thieu; message chua ack, Unacked tang.");
        return;
    }

    Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] [{workerName}] Nhan #{job.SubmissionId} (priority={job.Priority}){(ea.Redelivered ? " GIAO LAI" : string.Empty)}, cham {delaySeconds}s...");
    await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
    var score = Grade(job.AnswerText);
    Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] [{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority} (tong {Interlocked.Increment(ref done)})");
    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"[{workerName}] Grading.Worker dang lang nghe hang doi {MessagingNames.GradingQueue} tai {hostName}. Nhan Ctrl+C de dung.");
var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    stopping.TrySetResult();
};
AppDomain.CurrentDomain.ProcessExit += (_, _) => stopping.TrySetResult();
await stopping.Task;

static int Grade(string answerText) => answerText.Length switch
{
    >= 80 => 10,
    >= 40 => 8,
    >= 12 => 6,
    _ => 3
};
