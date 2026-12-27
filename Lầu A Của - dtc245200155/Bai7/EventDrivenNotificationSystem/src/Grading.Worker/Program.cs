using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

Console.OutputEncoding = Encoding.UTF8;

var hostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
var userName = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "guest";
var password = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? "guest";
var clientName = StudentInfo.ClientName("Grading.Worker");

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Console.WriteLine($"[{clientName}] Dang dung an toan...");
    cts.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = hostName,
    UserName = userName,
    Password = password,
    ClientProvidedName = clientName
};

await using var connection = await factory.CreateConnectionAsync(cts.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: cts.Token);

// 1. Khai báo hàng đợi công việc bền edusubmit.grading.jobs
await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null,
    cancellationToken: cts.Token);

// 2. Khai báo Topic Exchange edusubmit.submission.events để phát sự kiện sau khi chấm
await channel.ExchangeDeclareAsync(
    exchange: MessagingNames.SubmissionEventsExchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false,
    cancellationToken: cts.Token);

await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: cts.Token);

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    PropertyNameCaseInsensitive = true
};

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());
    GradingJobMessage? job;
    try
    {
        job = JsonSerializer.Deserialize<GradingJobMessage>(rawJson, jsonOptions);
        if (job is null || job.SubmissionId <= 0)
            throw new JsonException("GradingJobMessage khong hop le.");
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"[{clientName}] [NACK requeue=false] Du lieu hong: {ex.Message}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    Console.WriteLine(
        $"[{clientName}] Nhan job #{job.SubmissionId} | SV={job.StudentId} | Assignment={job.AssignmentId} | Len={job.AnswerText.Length}");

    // Giả lập thời gian chấm bài 2 giây
    await Task.Delay(TimeSpan.FromSeconds(2), cts.Token);

    var score = GradeAnswer(job.AnswerText);
    var gradedEvent = new SubmissionGradedEvent(
        EventId: StudentInfo.NewEventId("graded"),
        SubmissionId: job.SubmissionId,
        AssignmentId: job.AssignmentId,
        StudentId: job.StudentId,
        Score: score,
        Status: "Graded",
        GradedAt: DateTimeOffset.UtcNow);

    // QUAN TRỌNG: Phát sự kiện submission.graded lên Topic Exchange TRƯỚC, ACK job SAU
    // Worker không gọi Notification.Api qua HTTP và không biết ai đang lắng nghe sự kiện!
    var eventBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(gradedEvent, jsonOptions));
    var eventProps = new BasicProperties
    {
        MessageId = gradedEvent.EventId,
        ContentType = "application/json",
        DeliveryMode = DeliveryModes.Persistent
    };

    var routingKey = MessagingNames.SubmissionGradedRoutingKey;
    await channel.BasicPublishAsync(
        exchange: MessagingNames.SubmissionEventsExchange,
        routingKey: routingKey,
        mandatory: false,
        basicProperties: eventProps,
        body: eventBody,
        cancellationToken: cts.Token);

    Console.WriteLine(
        $"[{clientName}] Cham xong #{job.SubmissionId} -> Score={score}/10 | Da phat [{routingKey}] (EventId={gradedEvent.EventId}) len '{MessagingNames.SubmissionEventsExchange}'");

    // ACK job sau khi đã publish sự kiện thành công
    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
    Console.WriteLine($"[{clientName}] [ACK] Hoan tat DeliveryTag={ea.DeliveryTag} (#{job.SubmissionId}).");
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer,
    cancellationToken: cts.Token);

Console.WriteLine(
    $"[{clientName}] Dang lang nghe queue '{MessagingNames.GradingQueue}' -> phat su kien len '{MessagingNames.SubmissionEventsExchange}'. Nhan Ctrl+C de dung.");

try { await Task.Delay(Timeout.Infinite, cts.Token); } catch (OperationCanceledException) { }

// Quy tắc chấm đúng theo yêu cầu: >=80 -> 10, >=40 -> 8, >=12 -> 6, còn lại -> 3
static int GradeAnswer(string answerText)
{
    var len = answerText.Trim().Length;
    return len switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _ => 3
    };
}
