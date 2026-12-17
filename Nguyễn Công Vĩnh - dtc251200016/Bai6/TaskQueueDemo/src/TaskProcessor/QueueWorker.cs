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
    private readonly int _delaySeconds = configuration.GetValue("Worker:DelaySeconds", 2);
    private readonly ushort _prefetchCount = configuration.GetValue<ushort>("Worker:PrefetchCount", 1);
    private int _done;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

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
            var json = Encoding.UTF8.GetString(ea.Body.Span);

            TaskMessage? task;
            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(json);
            }
            catch (JsonException)
            {
                task = null;
            }

            if (task is null)
            {
                logger.LogWarning("[{Worker}] Thong diep hong, tu choi (nack, requeue=false): {Json}",
                    _name, json);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            if (task.TaskName.StartsWith("tam-thoi") && !ea.Redelivered)
            {
                logger.LogWarning("[{Worker}] {TaskId} loi tam thoi -> nack, requeue=true (tra lai hang doi)",
                    _name, task.TaskId);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                return;
            }

            var lanGiao = ea.Redelivered ? " (GIAO LAI)" : "";
            logger.LogInformation("[{Worker}] Nhan {TaskId}: {TaskName}{Lan} -> dang xu ly {Delay}s...",
                _name, task.TaskId, task.TaskName, lanGiao, _delaySeconds);

            await Task.Delay(TimeSpan.FromSeconds(_delaySeconds));
            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);

            var tong = Interlocked.Increment(ref _done);
            logger.LogInformation("[{Worker}] Xong {TaskId} -> ack. Tong da xu ly: {Done}",
                _name, task.TaskId, tong);
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[{Worker}] Dang lang nghe '{Queue}' (prefetch = {Prefetch}). Nhan Ctrl+C de dung.",
            _name, QueueNames.TaskQueue, _prefetchCount);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}