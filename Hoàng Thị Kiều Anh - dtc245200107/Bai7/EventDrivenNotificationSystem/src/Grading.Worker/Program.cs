using System.Globalization;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var factory = new ConnectionFactory { HostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost", ClientProvidedName = $"Grading.Worker-{StudentInfo.Mssv}" };
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(MessagingNames.GradingQueue, true, false, false);
await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic, true, false);
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    try
    {
        var job = JsonSerializer.Deserialize<GradingJobMessage>(Encoding.UTF8.GetString(delivery.Body.Span));
        if (job is null || string.IsNullOrWhiteSpace(job.AnswerText)) { await channel.BasicNackAsync(delivery.DeliveryTag, false, false); return; }
        var score = Grade(job.AnswerText);
        await Task.Delay(TimeSpan.FromSeconds(2));
        var evt = new SubmissionGradedEvent(job.SubmissionId, job.AssignmentId, job.StudentId, score, "Graded", DateTimeOffset.UtcNow);
        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(evt));
        var props = new BasicProperties { ContentType = "application/json", MessageId = job.SubmissionId.ToString(CultureInfo.InvariantCulture), Type = nameof(SubmissionGradedEvent), Persistent = true };
        await channel.BasicPublishAsync(MessagingNames.SubmissionEventsExchange, MessagingNames.SubmissionGradedRoutingKey, false, props, body);
        Console.WriteLine($"{StudentInfo.Tag} Da cham submission {job.SubmissionId}: score={score}. Da phat event submission.graded.");
        await channel.BasicAckAsync(delivery.DeliveryTag, false);
    }
    catch (JsonException ex) { Console.Error.WriteLine($"{StudentInfo.Tag} JSON job loi: {ex.Message}"); await channel.BasicNackAsync(delivery.DeliveryTag, false, false); }
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue, false, consumer);
Console.WriteLine($"{StudentInfo.Tag} Grading.Worker dang nghe job va se phat event submission.graded.");
await Task.Delay(Timeout.InfiniteTimeSpan);

static int Grade(string text) => text.Trim().Length switch { >= 80 => 10, >= 40 => 8, >= 12 => 6, _ => 3 };
