using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

var hostName = configuration["RabbitMq:HostName"] ?? "localhost";
var port = int.TryParse(configuration["RabbitMq:Port"], out var configuredPort) ? configuredPort : 5673;
var userName = configuration["RabbitMq:UserName"] ?? "guest";
var password = configuration["RabbitMq:Password"] ?? "guest";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? configuration["Worker:Name"] ?? "W1";
var gradingDelay = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS") ?? configuration["Worker:GradingDelaySeconds"], out var seconds)
    ? Math.Clamp(seconds, 0, 3600)
    : 2;

using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    shutdown.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = hostName,
    Port = port,
    UserName = userName,
    Password = password,
    AutomaticRecoveryEnabled = true
};

Console.WriteLine($"[{workerName}] Connecting to RabbitMQ at {hostName}:{port}; default grading delay={gradingDelay}s.");
await using var connection = await factory.CreateConnectionAsync(shutdown.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: shutdown.Token);
await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true, exclusive: false,
    autoDelete: false, arguments: null, cancellationToken: shutdown.Token);

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    GradingJobMessage? job;
    try
    {
        job = JsonSerializer.Deserialize<GradingJobMessage>(delivery.Body.Span);
        if (job is null || string.IsNullOrWhiteSpace(job.StudentId) || string.IsNullOrWhiteSpace(job.AnswerText))
            throw new JsonException("The grading job is empty or missing required fields.");
    }
    catch (Exception ex) when (ex is JsonException or NotSupportedException)
    {
        Console.Error.WriteLine($"[{workerName}] Invalid message; rejecting without requeue: {ex.Message}");
        await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, cancellationToken: shutdown.Token);
        return;
    }

    Console.WriteLine($"[{workerName}] Received submission={job.SubmissionId}, student={job.StudentId}, priority={job.Priority}.");
    try
    {
        var delay = job.Priority == 3 ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(gradingDelay);
        await Task.Delay(delay, shutdown.Token);
        var score = Grade(job.AnswerText);
        Console.WriteLine($"[{workerName}] Da cham submission={job.SubmissionId}, score={score}, priority={job.Priority}.");
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: shutdown.Token);
    }
    catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
    {
        Console.WriteLine($"[{workerName}] Stopping during grading; delivery remains unacked and will be requeued when connection closes.");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"[{workerName}] Grading failed for submission={job.SubmissionId}: {ex.Message}; requeueing.");
        try { await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, cancellationToken: CancellationToken.None); }
        catch (Exception nackError) { Console.Error.WriteLine($"[{workerName}] NACK failed; broker will recover the unacked delivery: {nackError.Message}"); }
    }
};

var consumerTag = await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false, consumer,
    cancellationToken: shutdown.Token);
Console.WriteLine($"[{workerName}] Consuming {MessagingNames.GradingQueue}. Press Ctrl+C to stop.");
try
{
    await Task.Delay(Timeout.InfiniteTimeSpan, shutdown.Token);
}
catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }

try { await channel.BasicCancelAsync(consumerTag, cancellationToken: CancellationToken.None); }
catch (Exception ex) { Console.Error.WriteLine($"[{workerName}] Consumer cancellation notice: {ex.Message}"); }

static int Grade(string answerText) => answerText.Length switch
{
    >= 80 => 10,
    >= 40 => 8,
    >= 12 => 6,
    _ => 3
};
