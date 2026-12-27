using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Grading.Worker;

public sealed class GradingQueueWorker(IConnection connection, IConfiguration configuration,
    ILogger<GradingQueueWorker> logger) : BackgroundService
{
    private readonly string _name = Environment.GetEnvironmentVariable("WORKER_NAME") ?? configuration["Worker:Name"] ?? "W1";
    private readonly int _delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var delay)
        ? Math.Clamp(delay, 1, 600) : configuration.GetValue("Worker:DelaySeconds", 2);
    private readonly ushort _prefetch = (ushort)Math.Clamp(configuration.GetValue("Worker:PrefetchCount", 1), 1, 1000);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true, exclusive: false,
            autoDelete: false, arguments: null, cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, _prefetch, false, stoppingToken);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            GradingJobMessage? job;
            try
            {
                job = JsonSerializer.Deserialize<GradingJobMessage>(Encoding.UTF8.GetString(ea.Body.Span));
                if (job is null || string.IsNullOrWhiteSpace(job.StudentId) || string.IsNullOrWhiteSpace(job.AnswerText))
                    throw new JsonException("Invalid grading message.");
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                logger.LogError(ex, "[{Worker}] Invalid payload; reject without requeue", _name);
                await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: false);
                return;
            }

            logger.LogInformation("[{Worker}] Nhan #{SubmissionId} (priority={Priority}){Redelivered}; cham {Seconds}s...",
                _name, job.SubmissionId, job.Priority, ea.Redelivered ? " GIAO LAI" : string.Empty, _delaySeconds);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_delaySeconds), stoppingToken);
                var score = job.AnswerText.Length >= 80 ? 10 : job.AnswerText.Length >= 40 ? 8
                    : job.AnswerText.Length >= 12 ? 6 : 3;
                logger.LogInformation("[{Worker}] Da cham submission {SubmissionId}: score={Score}, student={StudentId}, priority={Priority}",
                    _name, job.SubmissionId, score, job.StudentId, job.Priority);
                await channel.BasicAckAsync(ea.DeliveryTag, false, cancellationToken: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // No ack: RabbitMQ redelivers when this channel closes.
                logger.LogWarning("[{Worker}] Stopping during submission {SubmissionId}; leave unacked", _name, job.SubmissionId);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "[{Worker}] Temporary grading failure for {SubmissionId}; requeue", _name, job.SubmissionId);
                await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: true);
            }
        };
        await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false, consumer,
            cancellationToken: stoppingToken);
        logger.LogInformation("[{Worker}] Dang lang nghe hang doi {Queue} tai {Host}", _name,
            MessagingNames.GradingQueue, Environment.GetEnvironmentVariable("RabbitMq__HostName")
                ?? configuration["RabbitMq:HostName"] ?? "localhost");
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
