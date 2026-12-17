using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Notification.Worker;

// Deliberately consumes the SAME queue to demonstrate competing consumers (BT4).
// It steals grading jobs; it does not broadcast them.
public sealed class QueueWorker(IConnection connection, ILogger<QueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true, exclusive: false,
            autoDelete: false, arguments: null, cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var job = JsonSerializer.Deserialize<GradingJobMessage>(Encoding.UTF8.GetString(ea.Body.Span));
            if (job is null)
            {
                await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: false);
                return;
            }
            logger.LogWarning("[Notification] Ghi nhat ky submission {Id} cua {Student}; bai nay khong duoc grading worker cham",
                job.SubmissionId, job.StudentId);
            await channel.BasicAckAsync(ea.DeliveryTag, false, cancellationToken: stoppingToken);
        };
        await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false, consumer,
            cancellationToken: stoppingToken);
        logger.LogInformation("Notification.Worker is listening on the SAME queue {Queue}", MessagingNames.GradingQueue);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
