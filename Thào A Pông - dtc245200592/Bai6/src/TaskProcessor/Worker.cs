using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class Worker(ILogger<Worker> logger, IConfiguration configuration) : BackgroundService
{
    private const string QueueName = "demo.task.queue";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:HostName"] ?? "localhost",
            UserName = configuration["RabbitMQ:UserName"] ?? "guest",
            Password = configuration["RabbitMQ:Password"] ?? "guest",
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
        };
        await using var connection = await factory.CreateConnectionAsync("TaskProcessor", stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(QueueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                var task = JsonSerializer.Deserialize(delivery.Body.Span, TaskMessageJsonContext.Default.TaskMessage)
                    ?? throw new InvalidDataException("Empty task message.");
                logger.LogInformation("Received task {TaskId}: {TaskName}", task.TaskId, task.TaskName);
                await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(task.DelaySeconds, 0, 120)), stoppingToken);
                logger.LogInformation("Completed task {TaskId}", task.TaskId);
                await channel.BasicAckAsync(delivery.DeliveryTag, false, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Invalid task message; rejecting delivery {DeliveryTag}", delivery.DeliveryTag);
                await channel.BasicNackAsync(delivery.DeliveryTag, false, false, stoppingToken);
            }
        };
        await channel.BasicConsumeAsync(QueueName, autoAck: false, consumer, stoppingToken);
        logger.LogInformation("TaskProcessor listening on {Queue}", QueueName);
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}

public sealed record TaskMessage(string TaskId, string TaskName, int DelaySeconds, DateTimeOffset CreatedAt);

[System.Text.Json.Serialization.JsonSerializable(typeof(TaskMessage))]
internal partial class TaskMessageJsonContext : System.Text.Json.Serialization.JsonSerializerContext;
