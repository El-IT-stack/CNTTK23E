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
    private readonly int _delaySeconds = int.TryParse(configuration["Worker:DelaySeconds"], out var d) ? d : 2;
    private readonly ushort _prefetchCount = ushort.TryParse(configuration["Worker:PrefetchCount"], out var p) ? p : (ushort)1;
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

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: _prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var rawJson = Encoding.UTF8.GetString(ea.Body.Span);
            TaskMessage? task;
            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(rawJson);
            }
            catch (JsonException)
            {
                Interlocked.Increment(ref _nacks);
                logger.LogWarning("[{W}] Thong diep hong, tu choi (nack, requeue=false): {Raw}", _name, rawJson);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            if (task is null)
            {
                Interlocked.Increment(ref _nacks);
                logger.LogWarning("[{W}] Thong diep rong, tu choi (nack, requeue=false).", _name);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase) && !ea.Redelivered)
            {
                Interlocked.Increment(ref _nacks);
                logger.LogWarning("[{W}] {Id} loi tam thoi -> nack, requeue=true (tra lai hang doi)", _name, task.TaskId);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                return;
            }

            var redelivered = ea.Redelivered ? " (GIAO LAI)" : string.Empty;
            var delay = task.Priority >= 3 ? 1 : _delaySeconds;
            logger.LogInformation("[{W}] Nhan {Id} (uu tien {P}): {Name}{Redelivered} -> dang xu ly {Delay}s...",
                _name, task.TaskId, task.Priority, task.TaskName, redelivered, delay);

            await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);

            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
            var total = Interlocked.Increment(ref _done);
            logger.LogInformation("[{W}] Xong {Id} -> ack. Tong da xu ly: {Done}", _name, task.TaskId, total);
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[{W}] Dang lang nghe hang doi {Queue} (prefetch={Prefetch})...",
            _name, QueueNames.TaskQueue, _prefetchCount);

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Host dung binh thuong khi nhan Ctrl+C
        }
        finally
        {
            logger.LogInformation("[{W}] Dung worker: {Done} viec xong, {Nack} lan nack", _name, _done, _nacks);
        }
    }
}
