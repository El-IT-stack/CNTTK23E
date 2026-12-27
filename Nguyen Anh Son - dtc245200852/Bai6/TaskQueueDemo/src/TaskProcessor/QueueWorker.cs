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
    private int _processedCount;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workerName = configuration["Worker:Name"] ?? "W1";
        var delaySeconds = configuration.GetValue<int?>("Worker:DelaySeconds") ?? 2;
        var prefetchCount = configuration.GetValue<ushort?>("Worker:PrefetchCount") ?? 1;

        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        // Prefetch: mỗi worker chỉ cầm tối đa N việc chưa ack
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            TaskMessage? task;
            string rawJson;
            try
            {
                rawJson = Encoding.UTF8.GetString(ea.Body.Span);
                task = JsonSerializer.Deserialize<TaskMessage>(rawJson);
            }
            catch (JsonException)
            {
                logger.LogWarning("[{Worker}] Thong diep hong, tu choi (nack, requeue=false): {Body}",
                    workerName, Encoding.UTF8.GetString(ea.Body.Span));
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }

            if (task is null)
            {
                logger.LogWarning("[{Worker}] Thong diep null, tu choi (nack, requeue=false)", workerName);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }

            try
            {
                var isRetry = ea.Redelivered ? " (GIAO LAI)" : string.Empty;
                logger.LogInformation("[{Worker}] Nhan {TaskId}: {TaskName}{Retry} -> dang xu ly {Delay}s...",
                    workerName, task.TaskId, task.TaskName, isRetry, delaySeconds);

                // Giả lập lỗi tạm thời ở lần giao đầu tiên nếu tên việc chứa "tam-thoi"
                if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase) && !ea.Redelivered)
                {
                    logger.LogWarning("[{Worker}] {TaskId} loi tam thoi -> nack, requeue=true (tra lai hang doi)",
                        workerName, task.TaskId);
                    await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
                    return;
                }

                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken);

                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
                var total = Interlocked.Increment(ref _processedCount);
                logger.LogInformation("[{Worker}] Xong {TaskId} -> ack. Tong da xu ly: {Total}",
                    workerName, task.TaskId, total);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "[{Worker}] Loi khi xu ly {TaskId} -> nack, requeue=true",
                    workerName, task.TaskId);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[{Worker}] Dang lang nghe '{Queue}' (Prefetch={Prefetch}, Delay={Delay}s)...",
            workerName, QueueNames.TaskQueue, prefetchCount, delaySeconds);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
