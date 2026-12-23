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
    private readonly string _workerName;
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
        _workerName = configuration["Worker:Name"] ?? "W1";
        _delaySeconds = configuration.GetValue("Worker:DelaySeconds", 2);
        _prefetchCount = configuration.GetValue<ushort>("Worker:PrefetchCount", 1);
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

        // Gioi han so tin nhan chua ACK ma moi worker duoc giu cung luc (chia deu viec)
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: _prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());

            TaskMessage? task;
            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(rawJson);
                if (task is null || string.IsNullOrWhiteSpace(task.TaskId))
                {
                    throw new JsonException("TaskMessage rong hoac thieu TaskId.");
                }
            }
            catch (JsonException ex)
            {
                Interlocked.Increment(ref _nacks);
                _logger.LogWarning(
                    "[{Worker}] JSON hong (deliveryTag={Tag}): {Error}. NACK va bo (requeue=false).",
                    _workerName,
                    ea.DeliveryTag,
                    ex.Message);

                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            // Truong hop loi tam thoi: chi thu lai 1 lan neu chua Redelivered
            if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase) && !ea.Redelivered)
            {
                Interlocked.Increment(ref _nacks);
                _logger.LogWarning(
                    "[{Worker}] Loi tam thoi khi xu ly {TaskId} ({TaskName}). NACK va dua lai hang doi (requeue=true).",
                    _workerName,
                    task.TaskId,
                    task.TaskName);

                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                return;
            }

            // Luyen tap PI 6.2: uu tien >= 3 chi delay 1 giay; con lai delay theo cau hinh
            var actualDelay = task.Priority >= 3 ? 1 : _delaySeconds;
            var redeliveredTag = ea.Redelivered ? " (GIAO LAI)" : string.Empty;

            _logger.LogInformation(
                "[{Worker}] Nhan {TaskId} (uu tien {Priority}) - {TaskName}{Redelivered}. Xu ly {Delay}s...",
                _workerName,
                task.TaskId,
                task.Priority,
                task.TaskName,
                redeliveredTag,
                actualDelay);

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(actualDelay), stoppingToken);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);

                var completed = Interlocked.Increment(ref _done);
                _logger.LogInformation(
                    "[{Worker}] Xong {TaskId} (uu tien {Priority}) -> da ACK. Tong da xong: {Done}",
                    _workerName,
                    task.TaskId,
                    task.Priority,
                    completed);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning(
                    "[{Worker}] Bi dung giua chung khi dang xu ly {TaskId} (chua ACK -> RabbitMQ se giao lai).",
                    _workerName,
                    task.TaskId);
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "[{Worker}] Dang lang nghe hang doi '{Queue}' (prefetch={Prefetch}, delay={Delay}s)...",
            _workerName,
            QueueNames.TaskQueue,
            _prefetchCount,
            _delaySeconds);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Dung em khi nhan Ctrl+C / SIGTERM
        }
        finally
        {
            _logger.LogInformation(
                "[{Worker}] Da dung. Tong ket: xong={Done}, nack={Nacks}.",
                _workerName,
                _done,
                _nacks);
        }
    }
}
