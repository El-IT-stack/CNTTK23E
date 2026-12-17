using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
namespace Grading.Worker;
public sealed class GradingService(ILogger<GradingService> logger, IConfiguration configuration) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory { HostName = configuration["RabbitMq:HostName"] ?? "localhost" };
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-max-priority"] = 3 }, cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, 1, global: false, cancellationToken: stoppingToken);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                var job = JsonSerializer.Deserialize<GradingJobMessage>(ea.Body.Span) ?? throw new InvalidDataException("Message body is empty.");
                var name = Environment.GetEnvironmentVariable("WORKER_NAME") ?? Environment.MachineName;
                var delay = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var seconds) ? Math.Clamp(seconds, 0, 120) : 2;
                logger.LogInformation("[{Worker}] Nhận #{Id} (priority={Priority}), chấm {Delay}s...", name, job.SubmissionId, job.Priority, delay);
                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);
                var score = Math.Clamp(5 + job.AnswerText.Trim().Length / 100, 0, 10);
                await channel.QueueDeclareAsync(MessagingNames.ResultsQueue, durable: true, exclusive: false, autoDelete: false,
                    arguments: null, cancellationToken: stoppingToken);
                var result = new GradingResultMessage(job.SubmissionId, score, name, DateTimeOffset.UtcNow);
                var resultBody = JsonSerializer.SerializeToUtf8Bytes(result);
                var resultProperties = new BasicProperties
                {
                    ContentType = "application/json",
                    MessageId = job.SubmissionId.ToString(),
                    Persistent = true
                };
                await channel.BasicPublishAsync(string.Empty, MessagingNames.ResultsQueue, mandatory: true,
                    basicProperties: resultProperties, body: resultBody, cancellationToken: stoppingToken);
                logger.LogInformation("[{Worker}] Đã chấm submission {Id}: score={Score}, student={Student}, priority={Priority}", name, job.SubmissionId, score, job.StudentId, job.Priority);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                logger.LogError(ex, "Không xử lý được message; đưa lại vào hàng đợi.");
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
            }
        };
        await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false, consumer, stoppingToken);
        logger.LogInformation("Grading Worker đang lắng nghe {Queue}. Nhấn Ctrl+C để dừng.", MessagingNames.GradingQueue);
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
