using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Grading.Worker;

public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IConnection _connection;
    private readonly string _workerName;

    public Worker(ILogger<Worker> logger, IConnection connection, IConfiguration configuration)
    {
        _logger = logger;
        _connection = connection;
        _workerName = Environment.GetEnvironmentVariable("WORKER_NAME")
            ?? configuration["Worker:Name"]
            ?? "Grading-W1";
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "[{Worker}] San sang nhan bai cham tu queue '{Queue}'.",
            _workerName,
            MessagingNames.GradingQueue);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var bodyText = Encoding.UTF8.GetString(ea.Body.ToArray());
            GradingJobMessage? job;

            try
            {
                job = JsonSerializer.Deserialize<GradingJobMessage>(bodyText);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "[{Worker}] JSON khong hop le. NACK requeue=false.", _workerName);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }

            if (job is null || job.SubmissionId <= 0 || string.IsNullOrWhiteSpace(job.StudentId))
            {
                _logger.LogError("[{Worker}] Du lieu GradingJobMessage khong hop le. NACK requeue=false.", _workerName);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }

            try
            {
                string redeliverTag = ea.Redelivered ? " [GIAO LAI]" : string.Empty;
                _logger.LogInformation(
                    "[{Worker}]{RedeliverTag} Nhan submission {SubmissionId}: student={StudentId}, assignment={AssignmentId}, priority={Priority}",
                    _workerName,
                    redeliverTag,
                    job.SubmissionId,
                    job.StudentId,
                    job.AssignmentId,
                    job.Priority);

                if (string.IsNullOrWhiteSpace(job.AnswerText))
                {
                    throw new ArgumentNullException(nameof(job.AnswerText), $"Submission {job.SubmissionId} thieu AnswerText, khong the cham diem.");
                }

                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);

                int score = CalculateScore(job.AnswerText);

                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);

                _logger.LogInformation(
                    "[{Worker}]{RedeliverTag} Da cham submission {SubmissionId}: score={Score}, student={StudentId}, priority={Priority}",
                    _workerName,
                    redeliverTag,
                    job.SubmissionId,
                    score,
                    job.StudentId,
                    job.Priority);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                _logger.LogWarning("[{Worker}] Dung dot ngot khi chua ACK submission {SubmissionId}.", _workerName, job.SubmissionId);
            }
            catch (ArgumentNullException ex)
            {
                _logger.LogError(ex, "[{Worker}] Loi khi cham submission {SubmissionId} do thieu AnswerText (khong ACK -> Unacked=1).", _workerName, job.SubmissionId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[{Worker}] Loi tam thoi khi cham submission {SubmissionId}. NACK requeue=true.", _workerName, job.SubmissionId);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: CancellationToken.None);
            }
        };

        await channel.BasicConsumeAsync(
            queue: MessagingNames.GradingQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Graceful shutdown
        }
        finally
        {
            if (channel.IsOpen)
            {
                await channel.CloseAsync();
            }
        }
    }

    private static int CalculateScore(string answerText)
    {
        int len = answerText.Trim().Length;
        if (len >= 80) return 10;
        if (len >= 40) return 8;
        if (len >= 12) return 6;
        return 3;
    }
}
