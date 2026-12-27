using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker : BackgroundService
{
    private readonly IConnection _connection;
    private readonly ILogger<QueueWorker> _logger;
    private readonly string _name;
    private readonly int _delaySeconds;
    private readonly ushort _prefetchCount;
    private int _done;
    private int _nacks;

    public QueueWorker(
        IConnection connection,
        IConfiguration configuration,
        ILogger<QueueWorker> logger)
    {
        _connection = connection;
        _logger = logger;
        _name = configuration["Worker:Name"] ?? "W1";
        _delaySeconds = int.TryParse(configuration["Worker:DelaySeconds"], out var delay) && delay > 0 ? delay : 2;
        _prefetchCount = ushort.TryParse(configuration["Worker:PrefetchCount"], out var prefetch) && prefetch > 0 ? prefetch : (ushort)1;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);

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

            // Trường hợp 3: JSON hỏng hoặc null -> nack(requeue: false) để loại bỏ
            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(json);
            }
            catch (JsonException)
            {
                task = null;
            }

            if (task is null || string.IsNullOrWhiteSpace(task.TaskId))
            {
                Interlocked.Increment(ref _nacks);
                _logger.LogWarning("[{W}] Thong diep hong, tu choi (nack, requeue=false): {Raw}", _name, json);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            // Trường hợp 2: Giả lập lỗi tạm thời ở lần giao đầu tiên -> nack(requeue: true)
            if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase) && !ea.Redelivered)
            {
                Interlocked.Increment(ref _nacks);
                _logger.LogWarning("[{W}] {Id} loi tam thoi -> nack, requeue=true (tra lai hang doi)", _name, task.TaskId);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                return;
            }

            // Trường hợp 1: Xử lý bình thường (ưu tiên >= 3 xử lý 1 giây, Slide 43-44)
            var delay = task.Priority >= 3 ? 1 : _delaySeconds;
            var redeliveredTag = ea.Redelivered ? " (GIAO LAI)" : string.Empty;
            _logger.LogInformation(
                "[{W}] Nhan {Id}: {TaskName} (uu tien {P}){Redelivered} -> dang xu ly {Delay}s...",
                _name, task.TaskId, task.TaskName, task.Priority, redeliveredTag, delay);

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);
                var totalDone = Interlocked.Increment(ref _done);
                _logger.LogInformation("[{W}] Xong {Id} -> ack. Tong da xu ly: {Total}", _name, task.TaskId, totalDone);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
            }
            catch (OperationCanceledException)
            {
                // Worker đang dừng giữa chừng: không ack để broker giao lại cho worker khác
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "[{W}] Dang lang nghe hang doi '{Queue}' (prefetch={Prefetch}, delay={Delay}s). Nhan Ctrl+C de dung.",
            _name, QueueNames.TaskQueue, _prefetchCount, _delaySeconds);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Dừng gọn theo tín hiệu Host
        }
        finally
        {
            _logger.LogInformation("[{W}] Dung worker: {Done} viec xong, {Nack} lan nack", _name, _done, _nacks);
        }
    }
}
