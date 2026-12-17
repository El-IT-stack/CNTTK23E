using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public class QueueWorker(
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
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: _prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        logger.LogInformation("[{W}] Dang lang nghe '{Queue}' (prefetch={Prefetch}, delay={Delay}s)...",
            _name, QueueNames.TaskQueue, _prefetchCount, _delaySeconds);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var tag = ea.DeliveryTag;

            try
            {
                var json = Encoding.UTF8.GetString(ea.Body.Span);
                var task = JsonSerializer.Deserialize<TaskMessage>(json);

                // Tình huống 3: JSON hỏng -> bỏ (requeue: false)
                if (task is null)
                {
                    Interlocked.Increment(ref _nacks);
                    logger.LogWarning("[{W}] Thong diep rong -> nack (requeue=false).", _name);
                    await channel.BasicNackAsync(tag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                    return;
                }

                // Tình huống 2 (mô phỏng lỗi tạm thời lần đầu): tam-thoi -> requeue: true
                if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase) && !ea.Redelivered)
                {
                    Interlocked.Increment(ref _nacks);
                    logger.LogWarning("[{W}] {TaskId} loi tam thoi -> nack, requeue=true (tra lai hang doi).", _name, task.TaskId);
                    await channel.BasicNackAsync(tag, multiple: false, requeue: true, cancellationToken: stoppingToken);
                    return;
                }

                var delay = task.Priority >= 3 ? 1 : _delaySeconds;
                var redeliveredText = ea.Redelivered ? " (GIAO LAI)" : string.Empty;
                logger.LogInformation("[{W}] Nhan {TaskId}: {TaskName} (uu tien {Priority}){Redelivered} -> dang xu ly {Delay}s...",
                    _name, task.TaskId, task.TaskName, task.Priority, redeliveredText, delay);

                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);

                // Tình huống 1: Xong -> xóa khỏi hàng đợi (Ack)
                await channel.BasicAckAsync(tag, multiple: false, cancellationToken: stoppingToken);
                var totalDone = Interlocked.Increment(ref _done);
                logger.LogInformation("[{W}] Xong {TaskId} -> ack. Tong da xu ly: {Done}", _name, task.TaskId, totalDone);
            }
            catch (JsonException)
            {
                // Tình huống 3: Lỗi giải mã JSON -> bỏ (requeue: false)
                Interlocked.Increment(ref _nacks);
                var raw = Encoding.UTF8.GetString(ea.Body.Span);
                logger.LogError("[{W}] Thong diep hong, tu choi (nack, requeue=false): {Raw}", _name, raw);
                await channel.BasicNackAsync(tag, multiple: false, requeue: false, cancellationToken: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Worker đang dừng: không ack để RabbitMQ giao lại cho worker khác
            }
            catch (Exception ex)
            {
                // Tình huống 2: Lỗi tạm thời -> trả lại hàng đợi thử lại (requeue: true)
                Interlocked.Increment(ref _nacks);
                logger.LogError(ex, "[{W}] Loi tam thoi -> nack (requeue=true).", _name);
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
            // Dừng gọn khi Host hủy stoppingToken
        }
        finally
        {
            logger.LogInformation("[{W}] Dung worker: {Done} viec xong, {Nack} lan nack.", _name, _done, _nacks);
        }
    }
}