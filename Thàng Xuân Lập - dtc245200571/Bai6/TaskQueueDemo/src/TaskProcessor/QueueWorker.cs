using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

/// <summary>
/// Worker Service xử lý công việc từ hàng đợi với cấu hình từ appsettings.json và quản lý vòng đời.
/// </summary>
public sealed class QueueWorker(
    IConnection connection,
    IOptions<RabbitMqOptions> rabbitOptions,
    IOptions<WorkerOptions> workerOptions,
    ILogger<QueueWorker> logger) : BackgroundService
{
    private readonly string _hostName = string.IsNullOrWhiteSpace(rabbitOptions.Value.HostName)
        ? "localhost"
        : rabbitOptions.Value.HostName;

    private readonly string _workerName = string.IsNullOrWhiteSpace(workerOptions.Value.Name)
        ? "W1"
        : workerOptions.Value.Name;

    private readonly int _delaySeconds = Math.Max(1, workerOptions.Value.DelaySeconds);
    private readonly ushort _prefetchCount = Math.Max((ushort)1, workerOptions.Value.PrefetchCount);

    private int _doneCount;
    private int _nackCount;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-max-priority"] = 3 },
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: _prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var payload = Encoding.UTF8.GetString(ea.Body.Span);
            TaskMessage? task = null;

            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(payload);
            }
            catch (JsonException)
            {
                // Truong hop 3a: JSON loi dinh dang -> nack requeue=false
            }

            // Truong hop 3: Thong diep hong JSON hoac thieu du lieu hop le -> loai bo (requeue: false)
            if (task is null ||
                string.IsNullOrWhiteSpace(task.TaskId) ||
                string.IsNullOrWhiteSpace(task.Description) ||
                task.Priority is < 1 or > 3)
            {
                Interlocked.Increment(ref _nackCount);
                logger.LogWarning(
                    "[{Worker}] Thong diep hong, tu choi (nack, requeue=false): {Payload}",
                    _workerName,
                    payload);

                await channel.BasicNackAsync(
                    ea.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: CancellationToken.None);
                return;
            }

            try
            {
                // Truong hop 2: Loi tam thoi o lan giao dau -> nack requeue=true de xu ly lai
                var isSimulatedTransient = !ea.Redelivered &&
                    (task.SimulateTransientError ||
                     task.Description.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase));

                if (isSimulatedTransient)
                {
                    Interlocked.Increment(ref _nackCount);
                    logger.LogWarning(
                        "[{Worker}] {TaskId} loi tam thoi -> nack, requeue=true (tra lai hang doi)",
                        _workerName,
                        task.TaskId);

                    await channel.BasicNackAsync(
                        ea.DeliveryTag,
                        multiple: false,
                        requeue: true,
                        cancellationToken: CancellationToken.None);
                    return;
                }

                var redeliveredNote = ea.Redelivered ? " (GIAO LAI)" : string.Empty;
                var effectiveDelay = task.Priority >= 3 ? 1 : _delaySeconds;

                logger.LogInformation(
                    "[{Worker}] Nhan {TaskId}: {Description}{Redelivered} (uu tien {Priority}) -> dang xu ly {Delay}s...",
                    _workerName,
                    task.TaskId,
                    task.Description,
                    redeliveredNote,
                    task.Priority,
                    effectiveDelay);

                await Task.Delay(TimeSpan.FromSeconds(effectiveDelay), stoppingToken);

                // Truong hop 1: Xu ly thanh cong -> ack de RabbitMQ xoa khoi hang doi
                await channel.BasicAckAsync(
                    ea.DeliveryTag,
                    multiple: false,
                    cancellationToken: CancellationToken.None);

                var totalDone = Interlocked.Increment(ref _doneCount);
                logger.LogInformation(
                    "[{Worker}] Xong {TaskId} -> ack. Tong da xu ly: {TotalDone}",
                    _workerName,
                    task.TaskId,
                    totalDone);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(
                    "[{Worker}] Dung khi dang xu ly {TaskId}, chua xac nhan ack de RabbitMQ giao lai.",
                    _workerName,
                    task.TaskId);
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _nackCount);
                logger.LogError(
                    ex,
                    "[{Worker}] Loi tam thoi khi xu ly {TaskId} -> nack, requeue=true",
                    _workerName,
                    task.TaskId);

                await channel.BasicNackAsync(
                    ea.DeliveryTag,
                    multiple: false,
                    requeue: true,
                    cancellationToken: CancellationToken.None);
            }
        };

        var consumerTag = await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation(
            "[{Worker}] Da ket noi {Host} | queue='{Queue}' | autoAck=false | prefetchCount={Prefetch} | delay={Delay}s | tag={Tag}",
            _workerName,
            _hostName,
            QueueNames.TaskQueue,
            _prefetchCount,
            _delaySeconds,
            consumerTag);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Dung gon gang khi Host phat tin hieu huy qua stoppingToken
        }

        try
        {
            if (channel.IsOpen)
            {
                await channel.BasicCancelAsync(consumerTag, noWait: false, CancellationToken.None);
                await channel.CloseAsync(CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "[{Worker}] Bo qua loi nho khi dong channel luc tat ung dung.", _workerName);
        }

        logger.LogInformation(
            "[{Worker}] Dung worker: {Done} viec xong, {Nack} lan nack",
            _workerName,
            _doneCount,
            _nackCount);
    }
}
