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
    private readonly int _delaySeconds = ReadInt(configuration["Worker:DelaySeconds"], 2, 0, 300);
    private readonly ushort _prefetchCount = (ushort)ReadInt(configuration["Worker:PrefetchCount"], 1, 1, 100);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: _prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            await ProcessMessageAsync(channel, eventArgs, stoppingToken);
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[{Worker}] dang nghe {Queue}", _name, QueueNames.TaskQueue);

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("[{Worker}] dung", _name);
        }
    }

    private async Task ProcessMessageAsync(
        IChannel channel,
        BasicDeliverEventArgs eventArgs,
        CancellationToken stoppingToken)
    {
        TaskMessage? task;
        try
        {
            var json = Encoding.UTF8.GetString(eventArgs.Body.Span);
            task = JsonSerializer.Deserialize<TaskMessage>(json);
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "[{Worker}] message khong phai JSON; NACK", _name);
            await channel.BasicNackAsync(eventArgs.DeliveryTag, false, false, stoppingToken);
            return;
        }

        if (task is null)
        {
            logger.LogWarning("[{Worker}] task rong; NACK", _name);
            await channel.BasicNackAsync(eventArgs.DeliveryTag, false, false, stoppingToken);
            return;
        }

        logger.LogInformation("[{Worker}] nhan {TaskId}: {TaskName}", _name, task.TaskId, task.TaskName);

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(_delaySeconds), stoppingToken);
            await channel.BasicAckAsync(eventArgs.DeliveryTag, false, stoppingToken);
            logger.LogInformation("[{Worker}] xong {TaskId}; ACK", _name, task.TaskId);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("[{Worker}] dung giua chung; message chua ACK se duoc giao lai", _name);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "[{Worker}] loi {TaskId}; NACK requeue", _name, task.TaskId);
            await channel.BasicNackAsync(eventArgs.DeliveryTag, false, true, stoppingToken);
        }
    }

    private static int ReadInt(string? value, int fallback, int min, int max) =>
        int.TryParse(value, out var parsed) ? Math.Clamp(parsed, min, max) : fallback;
}
