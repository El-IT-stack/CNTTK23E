using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IConnection _connection;
    private readonly IConfiguration _configuration;
    private readonly ConcurrentDictionary<string, int> _retryCounts = new();

    public Worker(ILogger<Worker> logger, IConnection connection, IConfiguration configuration)
    {
        _logger = logger;
        _connection = connection;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workerName = _configuration["Worker:Name"]
            ?? Environment.GetEnvironmentVariable("WORKER_NAME")
            ?? "W1";

        var prefetchCount = ushort.TryParse(_configuration["Worker:PrefetchCount"], out var p) ? p : (ushort)1;
        var processedCount = 0;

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
            prefetchCount: prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            var deliveryTag = eventArgs.DeliveryTag;
            var json = Encoding.UTF8.GetString(eventArgs.Body.Span);

            try
            {
                var task = JsonSerializer.Deserialize<TaskMessage>(json);
                if (task is null || string.IsNullOrWhiteSpace(task.TaskId))
                {
                    _logger.LogWarning("[{Worker}] Thong diep hong, tu choi (nack, requeue=false): {Json}", workerName, json);
                    await channel.BasicNackAsync(deliveryTag, multiple: false, requeue: false, stoppingToken);
                    return;
                }

                var isTransientError = task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase);
                if (isTransientError && _retryCounts.TryAdd(task.TaskId, 1))
                {
                    _logger.LogWarning("[{Worker}] {TaskId} loi tam thoi -> nack, requeue=true (tra lai hang doi)", workerName, task.TaskId);
                    await channel.BasicNackAsync(deliveryTag, multiple: false, requeue: true, stoppingToken);
                    return;
                }

                var isHandedOver = _retryCounts.ContainsKey(task.TaskId);
                var handoverNote = isHandedOver ? " (GIAO LAI)" : string.Empty;

                _logger.LogInformation("[{Worker}] Nhan {TaskId}: {TaskName}{Handover} -> dang xu ly 2s...",
                    workerName, task.TaskId, task.TaskName, handoverNote);

                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);

                await channel.BasicAckAsync(deliveryTag, multiple: false, stoppingToken);
                processedCount++;

                _logger.LogInformation("[{Worker}] Xong {TaskId} -> ack. Tong da xu ly: {Count}",
                    workerName, task.TaskId, processedCount);
            }
            catch (JsonException)
            {
                _logger.LogWarning("[{Worker}] Thong diep hong, tu choi (nack, requeue=false): {Json}", workerName, json);
                await channel.BasicNackAsync(deliveryTag, multiple: false, requeue: false, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                await channel.BasicNackAsync(deliveryTag, multiple: false, requeue: true, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[{Worker}] Loi tam thoi khi xu ly tag={Tag}", workerName, deliveryTag);
                await channel.BasicNackAsync(deliveryTag, multiple: false, requeue: true, stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation("[{Worker}] Dang lang nghe queue '{Queue}' (prefetch={Prefetch})...",
            workerName, QueueNames.TaskQueue, prefetchCount);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}