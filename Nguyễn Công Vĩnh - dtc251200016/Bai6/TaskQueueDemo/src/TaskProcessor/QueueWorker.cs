using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker(
    IConnection connection,
    IConfiguration configuration,
    ILogger<QueueWorker> logger) : BackgroundService
{
    private readonly string _name = configuration["Worker:Name"] ?? "W1";
    private readonly int _delaySeconds = configuration.GetValue("Worker:DelaySeconds", 2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var json = Encoding.UTF8.GetString(ea.Body.Span);
            var task = JsonSerializer.Deserialize<TaskMessage>(json);

            logger.LogInformation("[{Worker}] Nhan {TaskId}: {TaskName} -> dang xu ly {Delay}s...",
                _name, task?.TaskId, task?.TaskName, _delaySeconds);

            await Task.Delay(TimeSpan.FromSeconds(_delaySeconds));

            logger.LogInformation("[{Worker}] Xong {TaskId} (CHUA ack)", _name, task?.TaskId);
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[{Worker}] Dang lang nghe '{Queue}'. Nhan Ctrl+C de dung.",
            _name, QueueNames.TaskQueue);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}