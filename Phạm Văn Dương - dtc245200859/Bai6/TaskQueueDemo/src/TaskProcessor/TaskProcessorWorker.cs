using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

public sealed class TaskProcessorWorker : BackgroundService
{
    private const string QueueName = "task_queue";
    private readonly ILogger<TaskProcessorWorker> logger;

    public TaskProcessorWorker(ILogger<TaskProcessorWorker> logger)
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

        // Chi nhan 1 message moi lan; message chua xong se hien la Unacked.
        await channel.BasicQosAsync(0, 1, false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            try
            {
                var message = JsonSerializer.Deserialize<TaskMessage>(eventArgs.Body.Span)
                    ?? throw new JsonException("Thong diep JSON rong.");

                logger.LogInformation(
                    "[TaskProcessor] dang xu ly {Name} ({DurationMs} ms); autoAck=false",
                    message.Name,
                    message.DurationMs);

                await Task.Delay(message.DurationMs, stoppingToken);

                // Chi ACK sau khi da xu ly xong.
                await channel.BasicAckAsync(
                    deliveryTag: eventArgs.DeliveryTag,
                    multiple: false,
                    cancellationToken: CancellationToken.None);

                logger.LogInformation(
                    "[TaskProcessor] da lam xong {Name}; ACK",
                    message.Name);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Khong ACK khi ung dung dang dung; RabbitMQ se requeue message.
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "[TaskProcessor] loi; NACK va requeue");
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

        logger.LogInformation(
            "[TaskProcessor] dang cho queue {QueueName}; prefetch=1, autoAck=false",
            QueueName);

        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
