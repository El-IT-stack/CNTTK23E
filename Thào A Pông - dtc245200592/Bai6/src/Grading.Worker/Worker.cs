using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Grading.Worker;

public sealed class Worker(ILogger<Worker> logger, IConfiguration configuration) : BackgroundService
{
    private const string QueueName = "edusubmit.grading.queue";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:HostName"] ?? "localhost",
            UserName = configuration["RabbitMQ:UserName"] ?? "guest",
            Password = configuration["RabbitMQ:Password"] ?? "guest",
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
        };
        await using var connection = await factory.CreateConnectionAsync("Grading.Worker", stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(QueueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            GradingSubmission submission;
            try
            {
                submission = JsonSerializer.Deserialize<GradingSubmission>(delivery.Body.ToArray(), JsonOptions)
                    ?? throw new InvalidDataException("The submission message is empty.");
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Cannot read delivery {DeliveryTag}; leaving it unacknowledged for inspection", delivery.DeliveryTag);
                return;
            }

            if (string.IsNullOrWhiteSpace(submission.AnswerText))
            {
                logger.LogError("Missing answerText for submission {SubmissionId}; leaving delivery unacknowledged", submission.SubmissionId);
                return;
            }

            if (delivery.Redelivered)
                logger.LogWarning("GIAO LAI: submission {SubmissionId} was requeued after the previous worker disconnected", submission.SubmissionId);

            logger.LogInformation("Started grading {SubmissionId} for {StudentId}; deliveryTag={DeliveryTag}", submission.SubmissionId, submission.StudentId, delivery.DeliveryTag);
            var configuredDelay = int.TryParse(configuration["Grading:ProcessingDelaySeconds"], out var delay) ? delay : 10;
            var processingSeconds = Math.Clamp(submission.ProcessingSeconds > 0 ? submission.ProcessingSeconds : configuredDelay, 1, 120);
            await Task.Delay(TimeSpan.FromSeconds(processingSeconds), stoppingToken);

            var correct = string.Equals(submission.AnswerText.Trim(), submission.ExpectedAnswer.Trim(), StringComparison.Ordinal);
            logger.LogInformation("Grading completed: submission={SubmissionId}, result={Result}", submission.SubmissionId, correct ? "PASS" : "FAIL");
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
            logger.LogInformation("ACK sent for submission {SubmissionId}", submission.SubmissionId);
        };

        await channel.BasicConsumeAsync(QueueName, autoAck: false, consumer, stoppingToken);
        logger.LogInformation("Grading.Worker listening on {Queue}; prefetch=1, manual ACK", QueueName);
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}

public sealed record GradingSubmission(Guid SubmissionId, string StudentId, string AssignmentId, string Question, string? AnswerText, string ExpectedAnswer, int ProcessingSeconds, DateTimeOffset SubmittedAt);
