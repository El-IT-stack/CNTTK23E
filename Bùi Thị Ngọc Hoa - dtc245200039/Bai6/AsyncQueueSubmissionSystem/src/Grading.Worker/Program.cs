using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var rabbitMqHostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";

var factory = new ConnectionFactory { HostName = rabbitMqHostName };
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true,
    exclusive: false, autoDelete: false, arguments: null);

Console.WriteLine($"Grading.Worker dang lang nghe hang doi {MessagingNames.GradingQueue}.");
Console.WriteLine("Nhan Ctrl+C de dung worker.");

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var job = JsonSerializer.Deserialize<GradingJobMessage>(Encoding.UTF8.GetString(ea.Body.Span));
    if (job is null) { await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: false); return; }
    var score = Grade(job.AnswerText);
    await Task.Delay(TimeSpan.FromSeconds(2));       // gia lap cham
    Console.WriteLine($"Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}");
    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false, consumer: consumer);
await Task.Delay(Timeout.InfiniteTimeSpan);

static int Grade(string answerText)
{
    var length = answerText?.Trim().Length ?? 0;
    return length switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _ => 3
    };
}
