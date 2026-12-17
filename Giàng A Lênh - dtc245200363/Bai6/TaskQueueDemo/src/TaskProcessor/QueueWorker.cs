using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker(
    IConnection connection,
    IConfiguration configuration,
    ILogger<QueueWorker> logger) : BackgroundService
{
    private int _completed;
    private int _nacked;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(
            queue: QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        var prefetchCount = configuration.GetValue<ushort>("Worker:PrefetchCount", 1);
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var workerName = configuration["Worker:Name"] ?? "W1";
        var delaySeconds = configuration.GetValue("Worker:DelaySeconds", 2);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            var json = Encoding.UTF8.GetString(delivery.Body.Span);
            TaskMessage? task;
            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(json);
            }
            catch (JsonException)
            {
                Interlocked.Increment(ref _nacked);
                logger.LogWarning("[{Worker}] Thong diep hong, tu choi (nack, requeue=false): {Body}", workerName, json);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }

            if (task is null || string.IsNullOrWhiteSpace(task.TaskId) || string.IsNullOrWhiteSpace(task.TaskName))
            {
                Interlocked.Increment(ref _nacked);
                logger.LogWarning("[{Worker}] Thong diep thieu du lieu, tu choi (nack, requeue=false).", workerName);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }

            if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase)
                && !delivery.Redelivered)
            {
                Interlocked.Increment(ref _nacked);
                logger.LogWarning("[{Worker}] {TaskId} loi tam thoi -> nack, requeue=true", workerName, task.TaskId);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
                return;
            }

            var delay = task.Priority >= 3 ? 1 : delaySeconds;
            logger.LogInformation("[{Worker}] Nhan {TaskId} (priority={Priority}){Redelivered}, dang xu ly {Delay}s...",
                workerName, task.TaskId, task.Priority, delivery.Redelivered ? " GIAO LAI" : string.Empty, delay);

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);
                Interlocked.Increment(ref _completed);
                logger.LogInformation("[{Worker}] Xong {TaskId} -> ack. Tong da xu ly: {Completed}",
                    workerName, task.TaskId, Volatile.Read(ref _completed));
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Channel/connection shutdown will return any unacked message to the queue.
                throw;
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _nacked);
                logger.LogError(ex, "[{Worker}] Loi tam thoi khi xu ly {TaskId}; nack, requeue=true", workerName, task.TaskId);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[{Worker}] Dang lang nghe hang doi {Queue}. Prefetch={Prefetch}",
            workerName, QueueNames.TaskQueue, prefetchCount);

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("[{Worker}] Dung worker: {Completed} viec xong, {Nacked} lan nack.",
                workerName, Volatile.Read(ref _completed), Volatile.Read(ref _nacked));
        }
    }
}
