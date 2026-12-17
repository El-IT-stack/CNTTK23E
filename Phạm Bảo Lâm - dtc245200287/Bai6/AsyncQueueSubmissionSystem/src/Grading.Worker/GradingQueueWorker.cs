using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Grading.Worker;

public sealed class GradingQueueWorker(
    IConnection connection,
    IOptions<GradingWorkerOptions> options,
    ILogger<GradingQueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(
            cancellationToken: stoppingToken);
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

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            GradingJobMessage? job;
            try
            {
                job = JsonSerializer.Deserialize<GradingJobMessage>(eventArgs.Body.Span);
            }
            catch (JsonException exception)
            {
                logger.LogWarning(exception, "[{Worker}] Invalid job JSON; discarding", options.Value.Name);
                await channel.BasicNackAsync(eventArgs.DeliveryTag, false, requeue: false);
                return;
            }

            if (job is null || string.IsNullOrWhiteSpace(job.AnswerText))
            {
                logger.LogWarning("[{Worker}] Null job; discarding", options.Value.Name);
                await channel.BasicNackAsync(eventArgs.DeliveryTag, false, requeue: false);
                return;
            }

            var answerLength = job.AnswerText.Trim().Length;
            var score = answerLength >= 80 ? 10
                : answerLength >= 40 ? 8
                : answerLength >= 12 ? 6
                : 3;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(options.Value.DelaySeconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            var redelivery = eventArgs.Redelivered ? " (GIAO LAI)" : string.Empty;
            Console.WriteLine(
                $"[{options.Value.Name}] Da cham submission {job.SubmissionId}: score={score}, " +
                $"student={job.StudentId}, priority={job.Priority}{redelivery}");
            await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
        };

        try
        {
            await channel.BasicConsumeAsync(
                queue: MessagingNames.GradingQueue,
                autoAck: false,
                consumer: consumer,
                cancellationToken: stoppingToken);
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
