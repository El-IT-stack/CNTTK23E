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
                _nacks++;
                logger.LogWarning("[{W}] Thong diep hong, tu choi (nack, requeue=false): {Raw}", _name, json);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            try
            {
                // Mô phỏng lỗi tạm thời lần đầu nếu tên chứa "tam-thoi" và chưa được giao lại
                if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase) && !ea.Redelivered)
                {
                    _nacks++;
                    logger.LogWarning("[{W}] {Id} loi tam thoi -> nack, requeue=true (tra lai hang doi)", _name, task.TaskId);
                    await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                    return;
                }

                var delay = task.Priority >= 3 ? 1 : _delaySeconds;
                var redeliveredNote = ea.Redelivered ? " (GIAO LAI)" : string.Empty;
                logger.LogInformation("[{W}] Nhan {Id} (uu tien {P}){Note} -> dang xu ly {Delay}s...",
                    _name, task.TaskId, task.Priority, redeliveredNote, delay);

                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);

                _done++;
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
                logger.LogInformation("[{W}] Xong {Id} -> ack. Tong da xu ly: {Done}", _name, task.TaskId, _done);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Worker đang dừng, không ack để broker giao lại cho worker khác
            }
            catch (Exception ex)
            {
                _nacks++;
                logger.LogError(ex, "[{W}] Loi khi xu ly {Id} -> nack, requeue=true", _name, task.TaskId);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[{W}] Dang lang nghe '{Queue}' (prefetch={Prefetch})...",
            _name, QueueNames.TaskQueue, _prefetchCount);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("[{W}] Dung worker: {Done} viec xong, {Nack} lan nack", _name, _done, _nacks);
        }
    }
}
