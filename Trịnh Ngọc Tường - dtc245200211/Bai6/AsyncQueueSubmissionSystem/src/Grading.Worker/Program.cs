using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text.Json;

var hostName =
    Environment.GetEnvironmentVariable("RabbitMq__HostName")
    ?? "localhost";

var workerName =
    Environment.GetEnvironmentVariable("WORKER_NAME")
    ?? "W1";

var delaySeconds = int.TryParse(
    Environment.GetEnvironmentVariable(
        "GRADING_DELAY_SECONDS"),
    out var delay
) && delay > 0 ? delay : 2;

var queueName = Environment.GetEnvironmentVariable("RabbitMq__QueueName") ?? MessagingNames.GradingQueue;
var legacyDemo = Environment.GetEnvironmentVariable("Lab__LegacyMissingAnswer") == "true";

var factory = new ConnectionFactory
{
    HostName = hostName,
    Port = int.TryParse(Environment.GetEnvironmentVariable("RabbitMq__Port"), out var port) ? port : 5672
};

await using var connection =
    await factory.CreateConnectionAsync();

await using var channel =
    await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: queueName,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null
);

await channel.BasicQosAsync(
    prefetchSize: 0,
    prefetchCount: 1,
    global: false
);

var consumer = new AsyncEventingBasicConsumer(channel);

consumer.ReceivedAsync += async (_, ea) =>
{
    try
    {
        var job =
            JsonSerializer.Deserialize<GradingJobMessage>(
                ea.Body.Span);

        if (job is null ||
            (!legacyDemo && string.IsNullOrWhiteSpace(job.AnswerText)))
        {
            await channel.BasicNackAsync(
                ea.DeliveryTag,
                false,
                requeue: false
            );

            return;
        }

        var redelivered =
            ea.Redelivered ? "GIAO LAI" : "";

        Console.WriteLine(
            $"[{workerName}] Nhan #{job.SubmissionId} " +
            $"(priority={job.Priority}) {redelivered}, " +
            $"cham {delaySeconds}s..."
        );

        var score = Grade(job.AnswerText);

        await Task.Delay(
            TimeSpan.FromSeconds(delaySeconds)
        );

        Console.WriteLine(
            $"[{workerName}] Da cham submission " +
            $"{job.SubmissionId}: score={score}, " +
            $"student={job.StudentId}, " +
            $"priority={job.Priority}"
        );

        await channel.BasicAckAsync(
            ea.DeliveryTag,
            multiple: false
        );
    }
    catch (JsonException)
    {
        await channel.BasicNackAsync(
            ea.DeliveryTag,
            false,
            requeue: false
        );
    }
    catch (NullReferenceException ex) when (legacyDemo)
    {
        // PT1: giu nguyen thong diep chua ACK de quan sat Unacked = 1.
        Console.WriteLine($"[LAB PT1] {ex.GetType().Name}: AnswerText null; chua ACK. Tat Lab__LegacyMissingAnswer sau thi nghiem.");
    }
};

await channel.BasicConsumeAsync(
    queue: queueName,
    autoAck: false,
    consumer: consumer
);

Console.WriteLine(
    $"[{workerName}] Dang lang nghe hang doi " +
    queueName
);

Console.WriteLine("Nhan Ctrl+C de dung worker.");

await Task.Delay(Timeout.InfiniteTimeSpan);

static int Grade(string answerText)
{
    return answerText.Length switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _ => 3
    };
}
