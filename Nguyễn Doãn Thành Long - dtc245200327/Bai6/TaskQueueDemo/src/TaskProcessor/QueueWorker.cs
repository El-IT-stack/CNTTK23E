using System.Collections.Concurrent;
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
    private readonly string _name = configuration["Worker:Name"] ?? "W1";
    private readonly int _delaySeconds = Math.Max(0, configuration.GetValue("Worker:DelaySeconds", 2));
    private readonly ushort _prefetchCount = (ushort)Math.Clamp(configuration.GetValue("Worker:PrefetchCount", 1), 0, ushort.MaxValue);
    private readonly ConcurrentDictionary<string, byte> _seenTempRetries = new();

    private int _done;
    private int _nacks;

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

        if (_prefetchCount > 0)
        {
            await channel.BasicQosAsync(
                prefetchSize: 0,
                prefetchCount: _prefetchCount,
                global: false,
                cancellationToken: stoppingToken);
        }

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            if (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            var rawJson = Encoding.UTF8.GetString(ea.Body.Span);
            TaskMessage? task;

            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(rawJson);
            }
            catch (JsonException)
            {
                task = null;
            }

            // Truong hop 3: thong diep hong -> tu choi va bo (khong dua lai hang doi)
            if (task is null)
            {
                Interlocked.Increment(ref _nacks);
                logger.LogWarning("[{W}] Thong diep hong, tu choi (nack, requeue=false): {Raw}", _name, rawJson);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }

            // Truong hop 2: loi tam thoi o lan giao dau -> tra lai hang doi de giao lai
            var isTempTask = task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase);
            var retryKey = $"{ea.BasicProperties.MessageId ?? task.TaskId}:{task.CreatedAt.UtcTicks}";
            var alreadySeenInWorker = isTempTask && !_seenTempRetries.TryAdd(retryKey, 0);

            if (isTempTask && !ea.Redelivered && !alreadySeenInWorker)
            {
                Interlocked.Increment(ref _nacks);
                logger.LogWarning("[{W}] {Id} loi tam thoi -> nack, requeue=true (tra lai hang doi)", _name, task.TaskId);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
                return;
            }

            var redeliverTag = (ea.Redelivered || alreadySeenInWorker) ? " (GIAO LAI)" : string.Empty;
            var effectiveDelay = task.Priority >= 3 ? 1 : _delaySeconds;

            logger.LogInformation(
                "[{W}] Nhan {Id}: {Name} (uu tien {P}){Redelivered} -> dang xu ly {Delay}s...",
                _name, task.TaskId, task.TaskName, task.Priority, redeliverTag, effectiveDelay);

            try
            {
                if (effectiveDelay > 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(effectiveDelay), stoppingToken);
                }

                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
                var doneTotal = Interlocked.Increment(ref _done);
                logger.LogInformation("[{W}] Xong {Id} -> ack. Tong da xu ly: {Done}", _name, task.TaskId, doneTotal);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Worker dung giua chung truoc khi ACK -> broker se tu dong giao lai thong diep
                logger.LogWarning("[{W}] Bi dung giua chung khi dang xu ly {Id} (chua ack).", _name, task.TaskId);
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation(
            "[{W}] Dang lang nghe '{Queue}' (Delay={Delay}s, Prefetch={Prefetch}). Nhan Ctrl+C de dung.",
            _name, QueueNames.TaskQueue, _delaySeconds, _prefetchCount);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Dung worker an toan
        }

        if (channel.IsOpen)
        {
            await channel.CloseAsync();
        }

        logger.LogInformation("[{W}] Dung worker: {Done} viec xong, {Nack} lan nack", _name, _done, _nacks);
    }
}
