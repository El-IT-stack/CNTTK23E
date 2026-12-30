using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var rabbitMqHostName = Environment.GetEnvironmentVariable("RabbitMq__HostName")
    ?? "localhost";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME")
    ?? "W1";
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var d)
    ? d : 2;

var factory = new ConnectionFactory { HostName = rabbitMqHostName };
await using var connection = await factory.CreateConnectionAsync($"Grading.Worker-{workerName}");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

Console.WriteLine($"[{workerName}] Grading.Worker dang lang nghe hang doi '{MessagingNames.GradingQueue}' (delay={delaySeconds}s).");
Console.WriteLine("Nhan Ctrl+C de dung worker.");

var gradedCount = 0;
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    GradingJobMessage? job;
    try
    {
        job = JsonSerializer.Deserialize<GradingJobMessage>(
            Encoding.UTF8.GetString(ea.Body.Span));
    }
    catch (JsonException)
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Thong diep JSON hong -> nack (requeue=false)");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    if (job is null)
    {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Thong diep rong -> nack (requeue=false)");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    var redeliverNote = ea.Redelivered ? " GIAO LAI" : "";
    Console.WriteLine(
        $"[{DateTime.Now:HH:mm:ss}] [{workerName}] Nhan #{job.SubmissionId} (priority={job.Priority}){redeliverNote}, cham {delaySeconds}s...");

    try
    {
        // PT1: Nếu answerText bị null (gửi thiếu answerText), Grade(...) sẽ ném NullReferenceException trước khi BasicAckAsync -> Unacked = 1
        var score = Grade(job.AnswerText);
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds)); // giả lập chấm
        var total = Interlocked.Increment(ref gradedCount);
        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss}] [{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority} (tong {total})");
        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
    }
    catch (Exception ex)
    {
        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss}] [{workerName}] LOI xu ly #{job.SubmissionId}: {ex.GetType().Name}: {ex.Message} -> chua ACK (Unacked = 1)");
    }
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

await Task.Delay(Timeout.InfiniteTimeSpan);

static int Grade(string answerText) => answerText.Trim().Length switch
{
    >= 80 => 10,
    >= 40 => 8,
    >= 12 => 6,
    _ => 3
};