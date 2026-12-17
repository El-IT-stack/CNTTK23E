
using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker : BackgroundService
{
    private readonly ILogger<QueueWorker> _logger;
    private readonly IConnection _connection;
    private readonly IConfiguration _configuration;

    public QueueWorker(
        ILogger<QueueWorker> logger,
        IConnection connection,
        IConfiguration configuration)
    {
        _logger = logger;
        _connection = connection;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        await using var channel =
            await _connection.CreateChannelAsync();

        // Khai bao hang doi
        await channel.QueueDeclareAsync(
            queue: QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null
        );

        // Gioi han so thong diep chua xu ly
        var prefetchCount =
            _configuration.GetValue<ushort>("Worker:PrefetchCount", 1);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: prefetchCount,
            global: false
        );

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += async (_, ea) =>
        {
            TaskMessage? task;

            // Doc thong diep
            try
            {
                var json = Encoding.UTF8.GetString(ea.Body.Span);

                task = JsonSerializer.Deserialize<TaskMessage>(json);

                if (task is null)
                {
                    throw new JsonException("Thong diep rong hoac khong hop le.");
                }
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Thong diep hong, tu choi.");

                await channel.BasicNackAsync(
                    ea.DeliveryTag,
                    multiple: false,
                    requeue: false
                );

                return;
            }

            // Xu ly cong viec
            try
            {
                var workerName =
                    _configuration["Worker:Name"] ?? "W1";

                var delaySeconds =
                    _configuration.GetValue<int>("Worker:DelaySeconds", 2);

                _logger.LogInformation(
                    "[{Worker}] Nhan {TaskId}: {TaskName}",
                    workerName,
                    task.TaskId,
                    task.TaskName
                );

                await Task.Delay(
                    TimeSpan.FromSeconds(delaySeconds),
                    stoppingToken
                );

                // Xu ly thanh cong -> ACK
                await channel.BasicAckAsync(
                    ea.DeliveryTag,
                    multiple: false
                );

                _logger.LogInformation(
                    "[{Worker}] Xong {TaskId} -> ACK",
                    workerName,
                    task.TaskId
                );
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                // Khi dung Worker, thong diep chua ACK
                // se duoc RabbitMQ dua tro lai hang doi.
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Loi xu ly {TaskId}, se thu lai",
                    task.TaskId
                );

                // Loi tam thoi -> NACK, dua lai hang doi
                await channel.BasicNackAsync(
                    ea.DeliveryTag,
                    multiple: false,
                    requeue: true
                );
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer
        );

        _logger.LogInformation(
            "Worker dang cho thong diep tu RabbitMQ..."
        );

        await Task.Delay(
            Timeout.Infinite,
            stoppingToken
        );
    }
}
