using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var d) ? d : 2;
var factory = new ConnectionFactory { HostName = hostName };

await using var connection = await factory.CreateConnectionAsync("Grading.Worker");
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
    var json = Encoding.UTF8.GetString(ea.Body.ToArray());
    var job = JsonSerializer.Deserialize<GradingJobMessage>(json);
    if (job is null)
    {
        Console.WriteLine("Thong diep rong -> nack, khong giao lai");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Nhan submission {job.SubmissionId} (priority={job.Priority}){(ea.Redelivered ? " (GIAO LAI)" : "")} -> dang cham {delaySeconds}s...");
    await Task.Delay(TimeSpan.FromSeconds(delaySeconds));

    var score = Grade(job.AnswerText);
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority}");

    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};

Console.WriteLine($"Grading.Worker {workerName} lang nghe '{MessagingNames.GradingQueue}' tai {hostName}, cham moi bai {delaySeconds}s. Nhan Enter de thoat.");
await channel.BasicConsumeAsync(queue: MessagingNames.GradingQueue, autoAck: false, consumer: consumer);

Console.ReadLine();

static int Grade(string? answer)
{
    var length = answer?.Trim().Length ?? 0;
    if (length >= 80) return 10;
    if (length >= 40) return 8;
    if (length >= 12) return 6;
    return 3;
}