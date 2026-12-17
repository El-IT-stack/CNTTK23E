using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace TaskProcessor;

public sealed class QueueWorker(
    IConnection connection,
    IConfiguration configuration,
    ILogger<QueueWorker> logger) : BackgroundService
{
    private readonly string _name = configuration["Worker:Name"] ?? $"W{Environment.ProcessId}";
    private readonly int _delaySeconds = Math.Clamp(configuration.GetValue("Worker:DelaySeconds", 2), 0, 3600);
    private readonly ushort _prefetchCount = (ushort)Math.Clamp(configuration.GetValue("Worker:PrefetchCount", 1), 1, ushort.MaxValue);
    private int _done;
    private int _nacks;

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

        await channel.BasicQosAsync(0, _prefetchCount, global: false, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                var json = Encoding.UTF8.GetString(ea.Body.Span);
                var task = JsonSerializer.Deserialize<TaskMessage>(json);
                if (task is null)
                {
                    Interlocked.Increment(ref _nacks);
                    logger.LogWarning("[{Worker}] Thong diep hong, tu choi (nack, requeue=false): {Payload}", _name, json);
                    await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                    return;
                }

                var delaySeconds = task.Priority >= 3 ? 1 : _delaySeconds;
                logger.LogInformation("[{Worker}] Nhan {TaskId} (uu tien {Priority}){Redelivered}, cham {Delay}s...",
                    _name, task.TaskId, task.Priority, ea.Redelivered ? " (GIAO LAI)" : string.Empty, delaySeconds);
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), stoppingToken);

                logger.LogInformation("[{Worker}] Xong {TaskId} -> ack. Tong da xu ly: {Done}",
                    _name, task.TaskId, Interlocked.Increment(ref _done));
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Do not ack: closing the connection returns this delivery to the queue.
            }
            catch (JsonException exception)
            {
                Interlocked.Increment(ref _nacks);
                logger.LogWarning(exception, "[{Worker}] JSON khong hop le, nack requeue=false", _name);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
            }
            catch (Exception exception)
            {
                Interlocked.Increment(ref _nacks);
                logger.LogError(exception, "[{Worker}] Loi xu ly {TaskId}; nack requeue=true", _name, ea.DeliveryTag);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[{Worker}] Dang lang nghe {Queue} tai {HostName}, prefetch={PrefetchCount}. Nhan Ctrl+C de dung worker.",
            _name, QueueNames.TaskQueue, connection.Endpoint.HostName, _prefetchCount);

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal host shutdown.
        }
        finally
        {
            logger.LogInformation("[{Worker}] Dung worker: {Done} viec xong, {Nacks} lan nack.", _name, _done, _nacks);
        }
    }
}
