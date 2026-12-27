using System.Globalization;
using System.Text;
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
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true, exclusive: false, autoDelete: false);
await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic,
    durable: true, autoDelete: false);
var routingKey = Environment.GetEnvironmentVariable("Demo__RoutingKey") ?? MessagingNames.SubmissionGradedRoutingKey;
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, args) =>
{
    var job = JsonSerializer.Deserialize<GradingJobMessage>(Encoding.UTF8.GetString(args.Body.Span));
    if (job is null)
    {
        await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false);
        return;
    }
    var score = Grade(job.AnswerText);
    await Task.Delay(TimeSpan.FromSeconds(2));
    var graded = new SubmissionGradedEvent(job.SubmissionId, job.AssignmentId, job.StudentId,
        score, "Graded", DateTimeOffset.UtcNow);
    await PublishGradedEventAsync(channel, graded, routingKey);
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da cham submission {job.SubmissionId}: score={score}. Da phat event {routingKey}.");
    await channel.BasicAckAsync(args.DeliveryTag, multiple: false);
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false, consumer: consumer);
Console.WriteLine($"{StudentInfo.Tag} Grading.Worker dang nghe job va se phat event {routingKey}.");
await Task.Delay(Timeout.InfiniteTimeSpan);

static async Task PublishGradedEventAsync(IChannel channel, SubmissionGradedEvent graded, string routingKey)
{
    var properties = new BasicProperties
    {
        ContentType = "application/json", MessageId = graded.SubmissionId.ToString(CultureInfo.InvariantCulture),
        Type = nameof(SubmissionGradedEvent), Persistent = true
    };
    await channel.BasicPublishAsync(MessagingNames.SubmissionEventsExchange,
        routingKey, mandatory: false, basicProperties: properties,
        body: Encoding.UTF8.GetBytes(JsonSerializer.Serialize(graded)));
}
static int Grade(string answerText) => answerText.Trim().Length switch
{
    >= 80 => 10, >= 40 => 8, >= 12 => 6, _ => 3
};

