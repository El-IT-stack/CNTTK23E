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
    private int _completedCount;
    private int _nackCount;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workerName = configuration["Worker:Name"] ?? "W1";
        var delaySeconds = Math.Max(0, configuration.GetValue("Worker:DelaySeconds", 2));
        var prefetchCount = Math.Clamp(
            configuration.GetValue<ushort>("Worker:PrefetchCount", 1),
            (ushort)1,
            ushort.MaxValue);

        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(
            queue: QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            try
            {
                var message = JsonSerializer.Deserialize<TaskMessage>(eventArgs.Body.Span);
                if (message is null)
                {
                    throw new JsonException("TaskMessage rong.");
                }

                var redeliveryText = eventArgs.Redelivered ? " - GIAO LAI" : string.Empty;
                Console.WriteLine(
                    $"[{workerName}] Nhan {message.TaskId} (uu tien {message.Priority}) - {message.TaskName}{redeliveryText}");

                if (message.TaskName.StartsWith("tam-thoi", StringComparison.OrdinalIgnoreCase) &&
                    !eventArgs.Redelivered)
                {
                    Interlocked.Increment(ref _nackCount);
                    Console.WriteLine($"[{workerName}] Loi tam thoi, NACK va requeue {message.TaskId}.");
                    await channel.BasicNackAsync(
                        eventArgs.DeliveryTag,
                        multiple: false,
                        requeue: true,
                        cancellationToken: stoppingToken);
                    return;
                }

                var effectiveDelay = message.Priority == 3 ? 1 : delaySeconds;
                await Task.Delay(TimeSpan.FromSeconds(effectiveDelay), stoppingToken);
                await channel.BasicAckAsync(
                    eventArgs.DeliveryTag,
                    multiple: false,
                    cancellationToken: stoppingToken);
                Interlocked.Increment(ref _completedCount);
                Console.WriteLine($"[{workerName}] Hoan thanh {message.TaskId}, ACK.");
            }
            catch (JsonException exception)
            {
                Interlocked.Increment(ref _nackCount);
                logger.LogWarning(exception, "JSON hong, NACK requeue=false");
                await channel.BasicNackAsync(
                    eventArgs.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: CancellationToken.None);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                logger.LogInformation("Worker dang dung truoc ACK; RabbitMQ se giao lai message.");
            }
            catch (Exception exception)
            {
                Interlocked.Increment(ref _nackCount);
                logger.LogError(exception, "Xu ly that bai, NACK requeue=true");
                if (channel.IsOpen)
                {
                    await channel.BasicNackAsync(
                        eventArgs.DeliveryTag,
                        multiple: false,
                        requeue: true,
                        cancellationToken: CancellationToken.None);
                }
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation(
            "TaskProcessor {WorkerName} dang nghe {Queue}, prefetch={PrefetchCount}",
            workerName,
            QueueNames.TaskQueue,
            prefetchCount);

        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        Console.WriteLine(
            $"Thong ke: thanh cong={Volatile.Read(ref _completedCount)}, NACK={Volatile.Read(ref _nackCount)}.");
        await base.StopAsync(cancellationToken);
    }
}
