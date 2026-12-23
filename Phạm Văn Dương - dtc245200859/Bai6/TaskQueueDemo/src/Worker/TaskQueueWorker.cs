using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

public sealed class TaskQueueWorker : BackgroundService
{
    private const string QueueName = "task_queue";
    private readonly ILogger<TaskQueueWorker> logger;

    public TaskQueueWorker(ILogger<TaskQueueWorker> logger)
    {
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = "localhost",
            UserName = "guest",
            Password = "guest",
            AutomaticRecoveryEnabled = true
        };

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            WorkItem? workItem = null;

            try
            {
                workItem = JsonSerializer.Deserialize<WorkItem>(eventArgs.Body.Span);
                if (workItem is null)
                {
                    throw new JsonException("Thong diep rong.");
                }

                logger.LogInformation(
                    "[Worker] dang xu ly {Name} ({DurationMs} ms)",
                    workItem.Name,
                    workItem.DurationMs);

                await Task.Delay(workItem.DurationMs, stoppingToken);

                logger.LogInformation(
                    "[Worker] da lam xong {Name}; bay gio moi ACK",
                    workItem.Name);

                // ACK chi duoc gui sau khi phan viec da hoan tat.
                await channel.BasicAckAsync(
                    deliveryTag: eventArgs.DeliveryTag,
                    multiple: false,
                    cancellationToken: CancellationToken.None);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Khong ACK khi ung dung dang dung; RabbitMQ se dua thong diep tro lai queue.
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "[Worker] xu ly thong diep that bai; NACK va requeue");

                await channel.BasicNackAsync(
                    deliveryTag: eventArgs.DeliveryTag,
                    multiple: false,
                    requeue: true,
                    cancellationToken: CancellationToken.None);
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[Worker] dang cho thong diep tai queue {QueueName}", QueueName);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }

    private sealed record WorkItem(
        Guid Id,
        string Name,
        int DurationMs,
        DateTimeOffset CreatedAt);
}
