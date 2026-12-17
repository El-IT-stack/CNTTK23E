using System.Text.Json;
using Messaging.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker(
    IConnection connection,
    IOptions<WorkerOptions> options,
    ILogger<QueueWorker> logger) : BackgroundService
{
    private int _processedCount;
    private int _nackCount;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var channel = await connection.CreateChannelAsync(
                cancellationToken: stoppingToken);
            await channel.QueueDeclareAsync(
                queue: QueueNames.TaskQueue,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null,
                cancellationToken: stoppingToken);
            await channel.BasicQosAsync(
                prefetchSize: 0,
                prefetchCount: options.Value.PrefetchCount,
                global: false,
                cancellationToken: stoppingToken);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (_, eventArgs) =>
            {
                TaskMessage? task;
                try
                {
                    task = JsonSerializer.Deserialize<TaskMessage>(eventArgs.Body.Span);
                }
                catch (JsonException exception)
                {
                    logger.LogWarning(exception, "{Worker}: invalid JSON; discarding message", options.Value.Name);
                    await channel.BasicNackAsync(eventArgs.DeliveryTag, false, requeue: false);
                    Interlocked.Increment(ref _nackCount);
                    return;
                }

                if (task is null || string.IsNullOrWhiteSpace(task.TaskName))
                {
                    logger.LogWarning("{Worker}: null task; discarding message", options.Value.Name);
                    await channel.BasicNackAsync(eventArgs.DeliveryTag, false, requeue: false);
                    Interlocked.Increment(ref _nackCount);
                    return;
                }

                if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase) &&
                    !eventArgs.Redelivered)
                {
                    logger.LogWarning("{Worker}: temporary failure for {TaskId}; requeueing",
                        options.Value.Name, task.TaskId);
                    await channel.BasicNackAsync(eventArgs.DeliveryTag, false, requeue: true);
                    Interlocked.Increment(ref _nackCount);
                    return;
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(options.Value.DelaySeconds), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }

                logger.LogInformation(
                    "[{Worker}] Processed task {TaskId}: {TaskName}, priority={Priority}{Redelivery}",
                    options.Value.Name,
                    task.TaskId,
                    task.TaskName,
                    task.Priority,
                    eventArgs.Redelivered ? " (GIAO LAI)" : string.Empty);
                await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
                Interlocked.Increment(ref _processedCount);
            };

            await channel.BasicConsumeAsync(
                queue: QueueNames.TaskQueue,
                autoAck: false,
                consumer: consumer,
                cancellationToken: stoppingToken);
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            logger.LogInformation(
                "[{Worker}] Dừng. Tổng việc xử lý thành công: {Processed}; tổng lần nack: {Nacks}",
                options.Value.Name,
                Volatile.Read(ref _processedCount),
                Volatile.Read(ref _nackCount));
        }
    }
}
