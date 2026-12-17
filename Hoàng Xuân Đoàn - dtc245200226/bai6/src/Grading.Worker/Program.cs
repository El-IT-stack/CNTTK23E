using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName")
    ?? Environment.GetEnvironmentVariable("RABBITMQ_HOST")
    ?? "localhost";
var userName = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "guest";
var password = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? "guest";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var delay)
    ? delay
    : 2;

var factory = new ConnectionFactory
{
    HostName = hostName,
    UserName = userName,
    Password = password,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};
await using var connection = await factory.CreateConnectionAsync($"Grading.Worker-{workerName}");
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(
    MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);
await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    try
    {
        var json = Encoding.UTF8.GetString(ea.Body.Span);
        var job = JsonSerializer.Deserialize<GradingJobMessage>(json);
        if (job is null)
            throw new JsonException("GradingJobMessage khong hop le.");

        var redelivered = ea.Redelivered ? " GIAO LAI" : string.Empty;
        Console.WriteLine($"[{workerName}] Nhan #{job.SubmissionId} (priority={job.Priority}){redelivered}, cham {delaySeconds}s...");
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds));

        var score = Grade(job.AnswerText);
        Console.WriteLine($"[{workerName}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority}");
        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
    }
    catch (JsonException)
    {
        Console.WriteLine("Thong diep hong, tu choi (nack requeue=false).");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Loi tam thoi: {ex.Message}; giao lai.");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
    }
};

await channel.BasicConsumeAsync(
    MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"[{workerName}] Grading.Worker dang lang nghe hang doi {MessagingNames.GradingQueue}. Nhan Ctrl+C de dung.");
await Task.Delay(Timeout.InfiniteTimeSpan);

static int Grade(string answer)
{
    return answer.Length switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _ => 3
    };
}
