using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var rabbitMqHostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var d) && d >= 0
    ? d
    : 2;

var factory = new ConnectionFactory { HostName = rabbitMqHostName };
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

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
        job = null;
    }

    if (job is null)
    {
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    var priority = job.Priority is >= 1 and <= 3 ? job.Priority : 1;
    var score = Grade(job.AnswerText);

    if (delaySeconds > 0)
    {
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
    }

    Console.WriteLine($"[{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={priority}");
    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"[{workerName}] Grading.Worker dang lang nghe hang doi {MessagingNames.GradingQueue} (delay={delaySeconds}s).");
Console.WriteLine("Nhan Ctrl+C de dung worker.");
await Task.Delay(Timeout.InfiniteTimeSpan);

static int Grade(string answerText)
{
    if (string.IsNullOrWhiteSpace(answerText)) return 0;
    var len = answerText.Trim().Length;
    if (len >= 80) return 10;
    if (len >= 40) return 8;
    if (len >= 12) return 6;
    return 3;
}