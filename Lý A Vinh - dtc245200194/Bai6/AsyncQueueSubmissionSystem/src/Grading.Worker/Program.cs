using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var rabbitMqHostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var d) ? d : 2;
var doneCount = 0;

var factory = new ConnectionFactory
{
    HostName = rabbitMqHostName,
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
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Thong diep hong -> nack(requeue=false)");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    var redelivered = ea.Redelivered ? " GIAO LAI," : string.Empty;
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Nhan #{job.SubmissionId} (priority={job.Priority}){redelivered} cham {delaySeconds}s...");

    await Task.Delay(TimeSpan.FromSeconds(delaySeconds));

    var score = Grade(job.AnswerText);
    doneCount++;
    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority} (tong {doneCount})");
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"[{workerName}] Grading.Worker dang lang nghe hang doi '{MessagingNames.GradingQueue}' tai {rabbitMqHostName}.");
Console.WriteLine("Nhan Ctrl+C de dung worker.");

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

try
{
    await Task.Delay(Timeout.Infinite, cts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine($"[{workerName}] Da dung. Tong da cham: {doneCount}");
}

static int Grade(string answerText) => answerText.Length switch
{
    >= 80 => 10,
    >= 40 => 8,
    >= 12 => 6,
    _ => 3
};
