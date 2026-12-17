using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker(
    IConnection connection,
    IOptions<WorkerOptions> options,
    ILogger<QueueWorker> logger) : BackgroundService
{
    private readonly ConcurrentDictionary<string, byte> _retriedTasks = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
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
            prefetchCount: checked((ushort)Math.Max(1, settings.PrefetchCount)),
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            TaskMessage? task;
            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(
                    Encoding.UTF8.GetString(delivery.Body.Span));
            }
            catch (JsonException exception)
            {
                logger.LogError(exception, "Thong diep {Tag} khong phai JSON hop le.", delivery.DeliveryTag);
                await channel.BasicNackAsync(
                    delivery.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            if (task is null)
            {
                logger.LogError("Thong diep {Tag} khong co du lieu cong viec.", delivery.DeliveryTag);
                await channel.BasicNackAsync(
                    delivery.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            try
            {
                logger.LogInformation(
                    "[{Worker}] Nhan {TaskId}: {TaskName}",
                    settings.Name,
                    task.TaskId,
                    task.TaskName);

                await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, settings.DelaySeconds)), stoppingToken);

                // Demonstrates a temporary failure and redelivery, as in the handout.
                if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase)
                    && _retriedTasks.TryAdd(task.TaskId, 0))
                {
                    await channel.BasicNackAsync(
                        delivery.DeliveryTag,
                        multiple: false,
                        requeue: true,
                        cancellationToken: stoppingToken);
                    logger.LogWarning("[{Worker}] {TaskId} loi tam thoi; nack va dua lai vao hang doi.", settings.Name, task.TaskId);
                    return;
                }

                logger.LogInformation("[{Worker}] Xong {TaskId}; ack.", settings.Name, task.TaskId);
                await channel.BasicAckAsync(
                    delivery.DeliveryTag,
                    multiple: false,
                    cancellationToken: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Leave the delivery unacked so RabbitMQ can redeliver it after shutdown.
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "[{Worker}] Loi khi xu ly {TaskId}; requeue.", settings.Name, task.TaskId);
                await channel.BasicNackAsync(
                    delivery.DeliveryTag,
                    multiple: false,
                    requeue: true,
                    cancellationToken: stoppingToken);
            }
        };

        var consumerTag = await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation(
            "[{Worker}] Dang lang nghe hang doi {Queue}. Nhan Ctrl+C de dung worker.",
            settings.Name,
            QueueNames.TaskQueue);

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal hosted-service shutdown.
        }
        finally
        {
            await channel.BasicCancelAsync(consumerTag, cancellationToken: CancellationToken.None);
        }
    }
}

public sealed class WorkerOptions
{
    public string Name { get; set; } = "W1";
    public int DelaySeconds { get; set; } = 2;
    public int PrefetchCount { get; set; } = 1;
}
