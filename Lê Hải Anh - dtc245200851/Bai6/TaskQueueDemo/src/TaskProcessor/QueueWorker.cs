using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker(IConnection connection, IConfiguration configuration,
    ILogger<QueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var name = configuration["Worker:Name"] ?? "W1";
        var delaySeconds = configuration.GetValue("Worker:DelaySeconds", 2);
        var prefetch = configuration.GetValue<ushort>("Worker:PrefetchCount", 1);
        if (delaySeconds < 0 || prefetch == 0)
            throw new InvalidOperationException("DelaySeconds phai >= 0 va PrefetchCount phai > 0.");
        var done = 0;
        var nacks = 0;
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(QueueNames.TaskQueue, durable: true, exclusive: false,
            autoDelete: false, arguments: null, cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, prefetch, false, stoppingToken);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            var json = Encoding.UTF8.GetString(delivery.Body.Span);
            TaskMessage? task;
            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(json);
            }
            catch (JsonException)
            {
                task = null;
            }
            if (task is null || string.IsNullOrWhiteSpace(task.TaskId)
                || string.IsNullOrWhiteSpace(task.TaskName) || task.Priority is < 1 or > 3)
            {
                await channel.BasicNackAsync(delivery.DeliveryTag, false, false, stoppingToken);
                nacks++;
                logger.LogWarning("[{Worker}] Thong diep hong, nack requeue=false: {Json}", name, json);
                return;
            }
            try
            {
                if (task.TaskName.StartsWith("tam-thoi", StringComparison.Ordinal) && !delivery.Redelivered)
                    throw new IOException("Loi tam thoi gia lap mot lan truoc khi giao lai.");

                var delay = task.Priority == 3 ? 1 : delaySeconds;
                logger.LogInformation("[{Worker}] Nhan {Id}: {Task} (uu tien {Priority}) {Redelivery}, xu ly {Seconds}s...",
                    name, task.TaskId, task.TaskName, task.Priority, delivery.Redelivered ? "GIAO LAI" : "", delay);
                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);
                await channel.BasicAckAsync(delivery.DeliveryTag, false, stoppingToken);
                done++;
                logger.LogInformation("[{Worker}] Xong {Id} -> ack. Tong da xu ly: {Done}", name, task.TaskId, done);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Closing the channel returns the unacknowledged delivery to the queue.
            }
            catch (IOException exception)
            {
                await channel.BasicNackAsync(delivery.DeliveryTag, false, true, stoppingToken);
                nacks++;
                logger.LogWarning(exception, "[{Worker}] {Id} loi tam thoi -> nack requeue=true", name, task.TaskId);
            }
        };
        await channel.BasicConsumeAsync(QueueNames.TaskQueue, autoAck: false,
            consumer: consumer, cancellationToken: stoppingToken);
        logger.LogInformation("[{Worker}] Dang nghe {Queue}, prefetch={Prefetch}", name, QueueNames.TaskQueue, prefetch);
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally
        {
            logger.LogInformation("[{Worker}] Dung worker: {Done} viec xong, {Nacks} lan nack", name, done, nacks);
        }
    }
}
