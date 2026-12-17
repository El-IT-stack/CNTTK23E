using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker(
    IConnection connection,
    ILogger<QueueWorker> logger,
    IConfiguration configuration) : BackgroundService
{
    private readonly string _name = configuration["Worker:Name"] ?? "W1";
    private readonly int _delaySeconds = configuration.GetValue("Worker:DelaySeconds", 2);
    private readonly int _prefetchCount = configuration.GetValue("Worker:PrefetchCount", 1);
    private int _done;
    private int _nacks;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(
            QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: (ushort)_prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                var json = Encoding.UTF8.GetString(ea.Body.Span);
                var task = JsonSerializer.Deserialize<TaskMessage>(json);
                if (task is null)
                    throw new JsonException("TaskMessage khong hop le.");

                var redelivered = ea.Redelivered ? " GIAO LAI" : string.Empty;
                var delay = task.Priority >= 3 ? 1 : _delaySeconds;
                logger.LogInformation("[{Worker}] Nhan {TaskId} (uu tien {Priority}){Redelivered}",
                    _name, task.TaskId, task.Priority, redelivered);

                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
                _done++;
                logger.LogInformation("[{Worker}] Xong {TaskId} -> ACK", _name, task.TaskId);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                await channel.BasicNackAsync(ea.DeliveryTag, false, true, stoppingToken);
            }
            catch (JsonException ex)
            {
                _nacks++;
                logger.LogWarning(ex, "[{Worker}] Thong diep hong -> NACK requeue=false", _name);
                await channel.BasicNackAsync(ea.DeliveryTag, false, false, stoppingToken);
            }
            catch (Exception ex)
            {
                _nacks++;
                logger.LogWarning(ex, "[{Worker}] Loi tam thoi -> NACK requeue=true", _name);
                await channel.BasicNackAsync(ea.DeliveryTag, false, true, stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(
            QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("[{Worker}] Dung worker: {Done} viec xong, {Nacks} lan nack",
            _name, _done, _nacks);
        await base.StopAsync(cancellationToken);
    }
}
