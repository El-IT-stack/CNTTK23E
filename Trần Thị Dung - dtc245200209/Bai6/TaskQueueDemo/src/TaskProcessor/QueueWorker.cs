using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public class QueueWorker(
    IConnection connection,
    IConfiguration configuration,
    ILogger<QueueWorker> logger)
    : BackgroundService
{
    private int _processedCount;
    private int _nackCount;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workerName = configuration["Worker:Name"] ?? "W1";
        var prefetchCount = configuration.GetValue<ushort>("Worker:PrefetchCount", 1);
        var delaySeconds = configuration.GetValue<int>("Worker:DelaySeconds", 2); // <-- MỚI THÊM

        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var tag = ea.DeliveryTag;
            var rawBody = Encoding.UTF8.GetString(ea.Body.Span);
            TaskMessage? task;

            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(rawBody);
            }
            catch (JsonException)
            {
                Interlocked.Increment(ref _nackCount);
                logger.LogWarning("[{Worker}] Thong diep hong, tu choi (nack, requeue=false): {Body}", workerName, rawBody);
                await channel.BasicNackAsync(tag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }

            if (task is null)
            {
                Interlocked.Increment(ref _nackCount);
                logger.LogWarning("[{Worker}] Thong diep rong, tu choi (nack, requeue=false)", workerName);
                await channel.BasicNackAsync(tag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }

            try
            {
                if (task.TaskName.Contains("tam-thoi") && !ea.Redelivered)
                {
                    Interlocked.Increment(ref _nackCount);
                    logger.LogWarning("[{Worker}] {TaskId} loi tam thoi -> nack, requeue=true (tra lai hang doi)", workerName, task.TaskId);
                    await channel.BasicNackAsync(tag, multiple: false, requeue: true, cancellationToken: stoppingToken);
                    return;
                }

                var redeliverNote = ea.Redelivered ? " (GIAO LAI)" : "";
                var actualDelay = task.Priority >= 3 ? 1 : delaySeconds;
                logger.LogInformation("[{Worker}] Nhan {TaskId} (uu tien {Priority}): {TaskName}{Note} -> dang xu ly {Delay}s...",
                    workerName, task.TaskId, task.Priority, task.TaskName, redeliverNote, actualDelay);

                await Task.Delay(TimeSpan.FromSeconds(actualDelay), stoppingToken);

                await channel.BasicAckAsync(tag, multiple: false, cancellationToken: stoppingToken);
                var total = Interlocked.Increment(ref _processedCount);
                logger.LogInformation("[{Worker}] Xong {TaskId} -> ack. Tong da xu ly: {Total}", workerName, task.TaskId, total);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Interlocked.Increment(ref _nackCount);
                logger.LogWarning(ex, "[{Worker}] {TaskId} loi tam thoi -> nack, requeue=true (tra lai hang doi)", workerName, task.TaskId);
                await channel.BasicNackAsync(tag, multiple: false, requeue: true, cancellationToken: stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("[{Worker}] Dung worker: {Done} viec xong, {Nack} lan nack",
                workerName, _processedCount, _nackCount);
        }
    }
}