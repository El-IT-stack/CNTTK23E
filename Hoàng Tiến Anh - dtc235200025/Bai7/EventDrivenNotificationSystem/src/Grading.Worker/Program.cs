using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var factory = new ConnectionFactory
{
    HostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost",
    ClientProvidedName = $"Grading.Worker-{StudentInfo.Mssv}"
};
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));
await channel.QueueDeclareAsync(MessagingNames.GradingQueue, true, false, false);
await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic, true, false);
await channel.BasicQosAsync(0, 1, false);
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    GradingJobMessage? job;
    try { job = JsonSerializer.Deserialize<GradingJobMessage>(delivery.Body.Span); }
    catch (JsonException) { job = null; }
    if (job is null || string.IsNullOrWhiteSpace(job.AnswerText))
    {
        await channel.BasicNackAsync(delivery.DeliveryTag, false, requeue: false);
        return;
    }
    var score = job.AnswerText.Trim().Length switch { >= 80 => 10, >= 40 => 8, >= 12 => 6, _ => 3 };
    await Task.Delay(TimeSpan.FromSeconds(2));
    var evt = new SubmissionGradedEvent(job.SubmissionId, job.AssignmentId, job.StudentId, score, "Graded", DateTimeOffset.UtcNow);
    // PT3: tạm thay routingKey thành "submission.grade", chạy lại; chụp xong khôi phục.
    await channel.BasicPublishAsync(exchange: MessagingNames.SubmissionEventsExchange,
        routingKey: MessagingNames.SubmissionGradedRoutingKey, mandatory: false,
        basicProperties: new BasicProperties { ContentType = "application/json", MessageId = job.SubmissionId.ToString(), Type = nameof(SubmissionGradedEvent), Persistent = true },
        body: JsonSerializer.SerializeToUtf8Bytes(evt));
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da cham submission {job.SubmissionId}: score={score}. Da phat event submission.graded.");
    // Publish được broker xác nhận rồi mới ACK job; giao lại vẫn có thể xảy ra.
    await channel.BasicAckAsync(delivery.DeliveryTag, false);
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue, false, consumer);
Console.WriteLine($"{StudentInfo.Tag} Grading.Worker dang nghe job va se phat event submission.graded. Ctrl+C de dung.");
await Task.Delay(Timeout.InfiniteTimeSpan);
