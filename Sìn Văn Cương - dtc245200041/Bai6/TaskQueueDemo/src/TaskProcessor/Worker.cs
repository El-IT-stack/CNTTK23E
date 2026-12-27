using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IConnection _connection;
    private readonly WorkerOptions _workerOptions;
    private readonly string _workerName;

    private int _processedCount;
    private int _nackCount;

    public Worker(
        ILogger<Worker> logger,
        IConnection connection,
        IOptions<WorkerOptions> workerOptions)
    {
        _logger = logger;
        _connection = connection;
        _workerOptions = workerOptions.Value;
        _workerName = Environment.GetEnvironmentVariable("WORKER_NAME")
            ?? _workerOptions.Name;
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
            prefetchCount: _workerOptions.PrefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "[{Worker}] Da ket noi RabbitMQ, lang nghe queue '{Queue}' (PrefetchCount={Prefetch}, DelaySeconds={Delay}).",
            _workerName,
            QueueNames.TaskQueue,
            _workerOptions.PrefetchCount,
            _workerOptions.DelaySeconds);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var bodyText = Encoding.UTF8.GetString(ea.Body.ToArray());
            TaskMessage? task = null;

            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(bodyText);
            }
            catch (JsonException ex)
            {
                _logger.LogError(
                    ex,
                    "[{Worker}] Thong diep JSON khong hop le (DeliveryTag={Tag}). Tu choi va khong requeue.",
                    _workerName,
                    ea.DeliveryTag);

                Interlocked.Increment(ref _nackCount);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }

            if (task is null || string.IsNullOrWhiteSpace(task.TaskId) || string.IsNullOrWhiteSpace(task.TaskName))
            {
                _logger.LogError(
                    "[{Worker}] Du lieu TaskMessage khong hop le (DeliveryTag={Tag}). Tu choi va khong requeue.",
                    _workerName,
                    ea.DeliveryTag);

                Interlocked.Increment(ref _nackCount);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }

            try
            {
                _logger.LogInformation(
                    "[{Worker}] Nhan cong viec: TaskId={TaskId}, TaskName={TaskName}, Priority={Priority}, Redelivered={Redelivered}",
                    _workerName,
                    task.TaskId,
                    task.TaskName,
                    task.Priority,
                    ea.Redelivered);

                // Mo phong loi tam thoi lan dau neu TaskName chua "temp-error"
                if (task.TaskName.Contains("temp-error", StringComparison.OrdinalIgnoreCase) && !ea.Redelivered)
                {
                    _logger.LogWarning(
                        "[{Worker}] Loi tam thoi khi xu ly {TaskId}. NACK voi requeue=true de xu ly lai.",
                        _workerName,
                        task.TaskId);

                    Interlocked.Increment(ref _nackCount);
                    await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
                    return;
                }

                int delaySeconds = task.Priority == 3 ? 1 : _workerOptions.DelaySeconds;
                _logger.LogInformation(
                    "[{Worker}] Dang xu ly {TaskId} (Priority={Priority}) trong {Delay} giay...",
                    _workerName,
                    task.TaskId,
                    task.Priority,
                    delaySeconds);

                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken);

                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
                Interlocked.Increment(ref _processedCount);

                _logger.LogInformation(
                    "[{Worker}] Da xu ly xong va ACK: TaskId={TaskId}",
                    _workerName,
                    task.TaskId);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                _logger.LogWarning(
                    "[{Worker}] Worker dang dung, khong ACK cong viec {TaskId}.",
                    _workerName,
                    task.TaskId);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "[{Worker}] Loi tam thoi khi xu ly {TaskId}. NACK voi requeue=true.",
                    _workerName,
                    task.TaskId);

                Interlocked.Increment(ref _nackCount);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: CancellationToken.None);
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
            // Worker stopping gracefully
        }
        finally
        {
            _logger.LogInformation(
                "[{Worker}] Thong ke khi dung: Tong da xu ly (ACK) = {Processed}, Tong NACK = {Nack}.",
                _workerName,
                _processedCount,
                _nackCount);

            if (channel.IsOpen)
            {
                await channel.CloseAsync();
            }
        }
    }
}
