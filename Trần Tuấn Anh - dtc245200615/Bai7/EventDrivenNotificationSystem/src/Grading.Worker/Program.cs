using System.Globalization;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var factory = new ConnectionFactory { HostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost", ClientProvidedName = $"Grading.Worker-{StudentInfo.Mssv}" };
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true, exclusive: false, autoDelete: false);
await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic, durable: true, autoDelete: false);
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    GradingJobMessage? job;
    try { job = JsonSerializer.Deserialize<GradingJobMessage>(Encoding.UTF8.GetString(delivery.Body.Span)); }
    catch (JsonException) { await channel.BasicNackAsync(delivery.DeliveryTag, false, false); return; }
    if (job is null) { await channel.BasicNackAsync(delivery.DeliveryTag, false, false); return; }
    var score = job.AnswerText.Trim().Length switch { >= 80 => 10, >= 40 => 8, >= 12 => 6, _ => 3 };
    await Task.Delay(TimeSpan.FromSeconds(2));
    var evt = new SubmissionGradedEvent(job.SubmissionId, job.AssignmentId, job.StudentId, score, "Graded", DateTimeOffset.UtcNow);
    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(evt));
    await channel.BasicPublishAsync(MessagingNames.SubmissionEventsExchange, MessagingNames.SubmissionGradedRoutingKey, false,
        new BasicProperties { ContentType = "application/json", MessageId = job.SubmissionId.ToString(CultureInfo.InvariantCulture), Type = nameof(SubmissionGradedEvent), Persistent = true }, body);
    Console.WriteLine($"{StudentInfo.Tag} Da cham submission {job.SubmissionId}: score={score}; da phat submission.graded");
    await channel.BasicAckAsync(delivery.DeliveryTag, false);
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false, consumer);
Console.WriteLine($"{StudentInfo.Tag} Grading.Worker dang nghe job; nhan Ctrl+C de dung.");
await Task.Delay(Timeout.InfiniteTimeSpan);
