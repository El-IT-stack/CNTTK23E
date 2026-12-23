using System.Text.Json;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TaskQueue.Contracts;

namespace TaskQueue.Worker;

public sealed class QueueWorker(
    IConfiguration configuration,
    ILogger<QueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:Host"] ?? "localhost",
            Port = configuration.GetValue("RabbitMQ:Port", 5672),
            UserName = configuration["RabbitMQ:User"] ?? "guest",
            Password = configuration["RabbitMQ:Password"] ?? "guest",
            AutomaticRecoveryEnabled = true
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(factory, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "RabbitMQ connection or consumer failed; reconnecting in 5 seconds.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ConsumeAsync(ConnectionFactory factory, CancellationToken stoppingToken)
    {
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync("task-queue-demo", durable: true, exclusive: false, autoDelete: false,
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, 1, global: false, cancellationToken: stoppingToken);

        var workerName = Environment.GetEnvironmentVariable("WORKER_NAME")
            ?? $"{Environment.MachineName}-{Environment.ProcessId}";
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                var item = JsonSerializer.Deserialize<WorkItem>(delivery.Body.Span)
                    ?? throw new JsonException("Queue message was empty.");
                logger.LogInformation("Worker {Worker} received {MessageId}: {Text}",
                    workerName, item.MessageId, item.Text);
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                logger.LogInformation("Worker {Worker} completed {MessageId}", workerName, item.MessageId);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Failed to process delivery {DeliveryTag}; returning it to the queue.",
                    delivery.DeliveryTag);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true,
                    cancellationToken: stoppingToken);
            }
        };

        await channel.BasicConsumeAsync("task-queue-demo", autoAck: false, consumer, stoppingToken);
        logger.LogInformation("Worker {Worker} is consuming task-queue-demo.", workerName);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
