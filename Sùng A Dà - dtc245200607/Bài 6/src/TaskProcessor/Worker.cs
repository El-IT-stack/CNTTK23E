using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker(IConnection connection, IConfiguration configuration, ILogger<QueueWorker> logger) : BackgroundService
{
    private readonly string _name = Environment.GetEnvironmentVariable("WORKER_NAME") ?? configuration["Worker:Name"] ?? "W1";
    private readonly int _delaySeconds = configuration.GetValue("Worker:DelaySeconds", 2);
    private readonly ushort _prefetch = (ushort)Math.Clamp(configuration.GetValue("Worker:PrefetchCount", 1), 1, 1000);
    private int _done;
    private int _nacks;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(QueueNames.TaskQueue, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, _prefetch, global: false, cancellationToken: stoppingToken);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            TaskMessage? task;
            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(Encoding.UTF8.GetString(ea.Body.Span));
                if (task is null || string.IsNullOrWhiteSpace(task.TaskId)) throw new JsonException("Empty task.");
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                Interlocked.Increment(ref _nacks);
                logger.LogError(ex, "[{Worker}] Invalid message; reject without requeue", _name);
                await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: false);
                return;
            }

            var delay = task.Priority >= 3 ? 1 : _delaySeconds;
            logger.LogInformation("[{Worker}] Nhan {Id} (uu tien {Priority}), dang xu ly {Seconds}s...",
                _name, task.TaskId, task.Priority, delay);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);
                var done = Interlocked.Increment(ref _done);
                logger.LogInformation("[{Worker}] Xong {Id}; ack. Tong da xu ly: {Count}", _name, task.TaskId, done);
                await channel.BasicAckAsync(ea.DeliveryTag, false, cancellationToken: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("[{Worker}] Stopping during {Id}; message remains unacked", _name, task.TaskId);
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _nacks);
                logger.LogError(ex, "[{Worker}] Temporary failure for {Id}; requeue", _name, task.TaskId);
                await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: true);
            }
        };
        await channel.BasicConsumeAsync(QueueNames.TaskQueue, autoAck: false, consumer, cancellationToken: stoppingToken);
        logger.LogInformation("[{Worker}] Listening on {Queue} at {Host}", _name, QueueNames.TaskQueue,
            configuration["RabbitMQ:HostName"] ?? "localhost");
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        logger.LogInformation("[{Worker}] Stopped: {Done} done, {Nack} nacks", _name, _done, _nacks);
    }
}
