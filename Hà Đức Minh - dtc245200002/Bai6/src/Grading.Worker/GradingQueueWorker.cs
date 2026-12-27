using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Grading.Worker;

public sealed class GradingQueueWorker(
    IConnection connection,
    ILogger<GradingQueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(
            queue: MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            await ProcessMessageAsync(channel, eventArgs, stoppingToken);
        };

        await channel.BasicConsumeAsync(
            queue: MessagingNames.GradingQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("Grading.Worker dang lang nghe {Queue}", MessagingNames.GradingQueue);
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task ProcessMessageAsync(
        IChannel channel,
        BasicDeliverEventArgs eventArgs,
        CancellationToken stoppingToken)
    {
        GradingJobMessage? job;
        try
        {
            job = JsonSerializer.Deserialize<GradingJobMessage>(
                Encoding.UTF8.GetString(eventArgs.Body.Span));
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Grading message khong hop le; NACK khong requeue");
            await channel.BasicNackAsync(eventArgs.DeliveryTag, false, false, stoppingToken);
            return;
        }

        if (job is null)
        {
            await channel.BasicNackAsync(eventArgs.DeliveryTag, false, false, stoppingToken);
            return;
        }

        logger.LogInformation("Nhan submission {SubmissionId}: dang cham...", job.SubmissionId);

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            var score = Grade(job.AnswerText);
            logger.LogInformation(
                "Da cham submission {SubmissionId}: score={Score}, student={StudentId}",
                job.SubmissionId, score, job.StudentId);

            // Chi ACK sau khi cham xong.
            await channel.BasicAckAsync(eventArgs.DeliveryTag, false, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Worker dung; submission {SubmissionId} chua ACK", job.SubmissionId);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Loi submission {SubmissionId}; NACK requeue", job.SubmissionId);
            await channel.BasicNackAsync(eventArgs.DeliveryTag, false, true, stoppingToken);
        }
    }

    private static int Grade(string answerText) =>
        string.IsNullOrWhiteSpace(answerText) ? 0 : Math.Min(10, Math.Max(1, answerText.Length / 8));
}
