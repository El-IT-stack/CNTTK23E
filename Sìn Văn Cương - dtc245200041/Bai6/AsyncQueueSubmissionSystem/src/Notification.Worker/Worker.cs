using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Notification.Worker;

public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IConnection _connection;

    public Worker(ILogger<Worker> logger, IConnection connection)
    {
        _logger = logger;
        _connection = connection;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(0, 1, false, stoppingToken);

        _logger.LogInformation(
            "[Notification.Worker] Lang nghe CUNG queue '{Queue}' (mo hinh competing consumers).",
            MessagingNames.GradingQueue);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var json = Encoding.UTF8.GetString(ea.Body.ToArray());
            var job = JsonSerializer.Deserialize<GradingJobMessage>(json);

            if (job is not null)
            {
                _logger.LogWarning(
                    "[Notification.Worker] Da lay thong diep submission {SubmissionId} (student={StudentId}) tu queue '{Queue}' -> Gui thong bao, nhung bai nay KHONG duoc Grading.Worker cham!",
                    job.SubmissionId,
                    job.StudentId,
                    MessagingNames.GradingQueue);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);
            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
        };

        await channel.BasicConsumeAsync(
            queue: MessagingNames.GradingQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
