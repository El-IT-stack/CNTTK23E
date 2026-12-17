using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text.Json;

var name = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var seconds = int.Parse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS") ?? "2");
var factory = new ConnectionFactory {
    HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost",
    Port = int.Parse(Environment.GetEnvironmentVariable("RabbitMQ__Port") ?? "25673")
};
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
var queue = Environment.GetEnvironmentVariable("GRADING_QUEUE") ?? MessagingNames.GradingQueue;
await channel.QueueDeclareAsync(queue, true, false, false);
await channel.BasicQosAsync(0, 1, false);
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, e) =>
{
    GradingJobMessage? job;
    try { job = JsonSerializer.Deserialize<GradingJobMessage>(e.Body.Span); }
    catch (JsonException) { job = null; }
    if (job is null || string.IsNullOrWhiteSpace(job.AnswerText))
    {
        await channel.BasicNackAsync(e.DeliveryTag, false, false);
        return;
    }
    Console.WriteLine($"[{name}] Nhan #{job.SubmissionId} priority={job.Priority} {(e.Redelivered ? "GIAO LAI" : "")}");
    await Task.Delay(TimeSpan.FromSeconds(seconds));
    int score = job.AnswerText.Length switch { >= 80 => 10, >= 40 => 8, >= 12 => 6, _ => 3 };
    Console.WriteLine($"[{name}] Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority}");
    await channel.BasicAckAsync(e.DeliveryTag, false);
};
await channel.BasicConsumeAsync(queue, false, consumer);
Console.WriteLine($"[{name}] Listening {queue}");
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
try { await Task.Delay(Timeout.Infinite, stop.Token); }
catch (OperationCanceledException) { }
