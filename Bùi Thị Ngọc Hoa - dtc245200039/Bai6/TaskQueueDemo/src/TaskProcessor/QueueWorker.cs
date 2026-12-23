using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker(
    IConnection connection,
    IConfiguration configuration,
    ILogger<QueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workerName = configuration["Worker:Name"] ?? "W1";
        var delaySeconds = configuration.GetValue<int>("Worker:DelaySeconds", 2);
        var prefetchCount = configuration.GetValue<ushort>("Worker:PrefetchCount", 1);
        var processedCount = 0;
        var nackCount = 0;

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
            prefetchCount: prefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += async (_, ea) =>
        {
            var json = Encoding.UTF8.GetString(ea.Body.ToArray());
            TaskMessage? task;

            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(json);
            }
            catch (JsonException)
            {
                logger.LogWarning(
                    "[{WorkerName}] Thong diep hong, tu choi (nack, requeue=false): {Json}",
                    workerName,
                    json);

                nackCount++;
                await channel.BasicNackAsync(
                    deliveryTag: ea.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            if (task is null)
            {
                logger.LogWarning(
                    "[{WorkerName}] Thong diep rong/null, tu choi (nack, requeue=false): {Json}",
                    workerName,
                    json);

                nackCount++;
                await channel.BasicNackAsync(
                    deliveryTag: ea.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            var isTemporaryFailure =
                task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase)
                && !ea.Redelivered;

            if (isTemporaryFailure)
            {
                logger.LogWarning(
                    "[{WorkerName}] {TaskId} loi tam thoi -> nack, requeue=true (tra lai hang doi)",
                    workerName,
                    task.TaskId);

                nackCount++;
                await channel.BasicNackAsync(
                    deliveryTag: ea.DeliveryTag,
                    multiple: false,
                    requeue: true,
                    cancellationToken: stoppingToken);
                return;
            }

            var delay = task.Priority >= 3 ? 1 : delaySeconds;
            var redeliverNote = ea.Redelivered ? " (GIAO LAI)" : string.Empty;
            logger.LogInformation(
                "[{WorkerName}] Nhan {TaskId} (uu tien {Priority}): {TaskName}{RedeliverNote} -> dang xu ly {DelaySeconds}s...",
                workerName,
                task.TaskId,
                task.Priority,
                task.TaskName,
                redeliverNote,
                delay);

            await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);

            processedCount++;
            await channel.BasicAckAsync(
                deliveryTag: ea.DeliveryTag,
                multiple: false,
                cancellationToken: stoppingToken);

            logger.LogInformation(
                "[{WorkerName}] Xong {TaskId} -> ack. Tong da xu ly: {ProcessedCount}",
                workerName,
                task.TaskId,
                processedCount);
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
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation(
                "[{WorkerName}] Dung worker: {Done} viec xong, {Nack} lan nack",
                workerName,
                processedCount,
                nackCount);
        }
    }
}