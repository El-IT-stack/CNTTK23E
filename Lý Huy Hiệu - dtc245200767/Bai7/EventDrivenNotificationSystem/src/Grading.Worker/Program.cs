using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var port = int.TryParse(Environment.GetEnvironmentVariable("RabbitMQ__Port"), out var envPort) ? envPort : 5673;
var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

var factory = new ConnectionFactory
{
    HostName = hostName,
    Port = port,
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

Console.WriteLine($"{StudentInfo.Tag} Grading.Worker da san sang | Queue: {MessagingNames.GradingQueue}");

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    GradingJobMessage? job = null;
    try
    {
        var json = Encoding.UTF8.GetString(ea.Body.ToArray());
        job = JsonSerializer.Deserialize<GradingJobMessage>(json, jsonOptions);
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Loi JSON job: {ex.Message}");
    }

    if (job is null)
    {
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Dang cham bai #{job.SubmissionId} ({job.StudentId} - {job.AssignmentCode})...");

    var length = (job.AnswerText ?? string.Empty).Trim().Length;
    var (score, feedback) = length switch
    {
        >= 80 => (10.0, $"Bai lam day du, chi tiet ({length} ky tu)."),
        >= 40 => (8.0, $"Bai lam kha tot ({length} ky tu)."),
        >= 12 => (6.0, $"Bai lam dat yeu cau co ban ({length} ky tu)."),
        _ => (3.0, $"Bai lam qua ngan ({length} ky tu).")
    };

    await Task.Delay(2000);

    var gradedEvent = new SubmissionGradedEvent(
        SubmissionId: job.SubmissionId,
        StudentId: job.StudentId,
        AssignmentCode: job.AssignmentCode,
        Score: score,
        Feedback: feedback,
        GradedAt: DateTimeOffset.UtcNow);

    var eventBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(gradedEvent));
    var props = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = $"GRADED-{job.SubmissionId}",
        Type = MessagingNames.SubmissionGradedRoutingKey,
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: MessagingNames.SubmissionEventsExchange,
        routingKey: MessagingNames.SubmissionGradedRoutingKey,
        mandatory: false,
        basicProperties: props,
        body: eventBody);

    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);

    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da cham #{job.SubmissionId}: {score}/10 -> phat {MessagingNames.SubmissionGradedRoutingKey} & ACK");
};

await channel.BasicConsumeAsync(
    queue: MessagingNames.GradingQueue,
    autoAck: false,
    consumer: consumer);

var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    tcs.TrySetResult();
};

await tcs.Task;
