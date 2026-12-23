using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public class QueueWorker(
    IConnection connection,
    ILogger<QueueWorker> logger,
    IConfiguration configuration) : BackgroundService
{
    private int _doneCount;
    private int _nackCount;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workerName = configuration["Worker:Name"] ?? "W1";
        var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        var prefetchCount = configuration.GetValue<ushort>("Worker:PrefetchCount", 1);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: prefetchCount, global: false, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var tag = ea.DeliveryTag;

            try
            {
                var json = Encoding.UTF8.GetString(ea.Body.Span);
                var task = JsonSerializer.Deserialize<TaskMessage>(json);

                if (task is null)
                {
                    logger.LogWarning("[{Worker}] Thong diep hong, bo qua: {Json}", workerName, json);
                    await channel.BasicNackAsync(tag, multiple: false, requeue: false);
                    Interlocked.Increment(ref _nackCount);
                    return;
                }

                // Uu tien 3 thi lam 1 giay (1000ms), con lai 2 giay (2000ms)
                var delayMs = task.Priority == 3 ? 1000 : 2000;
                logger.LogInformation("[{Worker}] Nhan {TaskId} (uu tien {Priority})...", workerName, task.TaskId, task.Priority);

                await Task.Delay(delayMs, stoppingToken);

                await channel.BasicAckAsync(tag, multiple: false);
                var total = Interlocked.Increment(ref _doneCount);
                logger.LogInformation("[{Worker}] Xong {TaskId} -> ack. Tong da xu ly: {Total}", workerName, task.TaskId, total);
            }
            catch (JsonException ex)
            {
                logger.LogError(ex, "[{Worker}] JSON khong hop le, loai bo thong diep", workerName);
                await channel.BasicNackAsync(tag, multiple: false, requeue: false);
                Interlocked.Increment(ref _nackCount);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "[{Worker}] Loi tam khi xu ly, dua lai vao hang doi", workerName);
                await channel.BasicNackAsync(tag, multiple: false, requeue: true);
                Interlocked.Increment(ref _nackCount);
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Binh thuong khi nhan Ctrl+C
        }
        finally
        {
            logger.LogInformation(
                "[{Worker}] DUNG -> Tong so viec da lam: {Done}, Tong so lan nack: {Nack}",
                workerName, _doneCount, _nackCount);
        }
    }
}