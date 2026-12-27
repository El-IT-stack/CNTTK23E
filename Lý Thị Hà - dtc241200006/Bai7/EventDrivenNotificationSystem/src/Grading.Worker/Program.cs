using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";

var factory = new ConnectionFactory
{
    HostName = hostName,
    ClientProvidedName = $"Grading.Worker-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false);

await channel.ExchangeDeclareAsync(
    exchange: MessagingNames.SubmissionEventsExchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false);

await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

Console.WriteLine(
    $"{StudentInfo.Tag} Grading.Worker dang lang nghe hang doi '{MessagingNames.GradingQueue}'. Nhan Ctrl+C de dung.");

var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
var eventProps = new BasicProperties
{
    ContentType = "application/json",
    DeliveryMode = DeliveryModes.Persistent
};

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());

    try
    {
        var job = JsonSerializer.Deserialize<GradingJobMessage>(rawJson, jsonOptions);
        if (job is null)
        {
            Console.WriteLine($"{StudentInfo.Tag} Job payload khong hop le -> NACK (khong requeue).");
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
            return;
        }

        Console.WriteLine(
            $"{StudentInfo.Tag} Nhan job cham bai #{job.SubmissionId} (sv={job.StudentId}, assignment={job.AssignmentId})...");

        // Mo phong thoi gian cham bai 2 giay
        await Task.Delay(TimeSpan.FromSeconds(2));

        var length = job.AnswerText.Trim().Length;
        var (score, feedback) = length switch
        {
            >= 80 => (10, "Bai lam day du, trinh bay chi tiet."),
            >= 40 => (8, "Bai lam tot, dung trong tam."),
            >= 12 => (6, "Bai lam dat yeu cau co ban."),
            _ => (3, "Bai lam qua ngan, can bo sung chi tiet.")
        };

        var gradedEvent = new SubmissionGradedEvent(
            SubmissionId: job.SubmissionId,
            AssignmentId: job.AssignmentId,
            StudentId: job.StudentId,
            Score: score,
            Feedback: feedback,
            GradedAt: DateTimeOffset.UtcNow);

        var eventBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(gradedEvent));

        // Phat su kien submission.graded TRUOC khi ACK job cham bai
        await channel.BasicPublishAsync(
            exchange: MessagingNames.SubmissionEventsExchange,
            routingKey: MessagingNames.SubmissionGradedRoutingKey,
            mandatory: false,
            basicProperties: eventProps,
            body: eventBody);

        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);

        Console.WriteLine(
            $"{StudentInfo.Tag} Da cham submission #{job.SubmissionId} -> score={score} ({length} ky tu) va phat su kien [{MessagingNames.SubmissionGradedRoutingKey}].");
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"{StudentInfo.Tag} Loi giai ma JSON job: {ex.Message} -> NACK (requeue=false).");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"{StudentInfo.Tag} Loi khi xu ly job: {ex.Message} -> NACK (requeue=true).");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
    }
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

var stopSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stopSignal.TrySetResult();
};

await stopSignal.Task;
Console.WriteLine($"{StudentInfo.Tag} Grading.Worker da dung.");
