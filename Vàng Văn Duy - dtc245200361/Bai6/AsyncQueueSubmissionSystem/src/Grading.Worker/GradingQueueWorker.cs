using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Grading.Worker;

public sealed class GradingQueueWorker(
    IConfiguration configuration,
    ILogger<GradingQueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:Host"] ?? "localhost",
            Port = configuration.GetValue("RabbitMQ:Port", 5672),
            UserName = configuration["RabbitMQ:User"] ?? "guest",
            Password = configuration["RabbitMQ:Password"] ?? "guest",
            AutomaticRecoveryEnabled = true
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(factory, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Grading consumer failed; reconnecting in 5 seconds.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ConsumeAsync(ConnectionFactory factory, CancellationToken stoppingToken)
    {
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync("edusubmit.grading", durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-max-priority"] = 3 },
            cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync("edusubmit.results", durable: true, exclusive: false, autoDelete: false,
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, 1, global: false, cancellationToken: stoppingToken);

        var workerName = Environment.GetEnvironmentVariable("WORKER_NAME")
            ?? $"{Environment.MachineName}-{Environment.ProcessId}";
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                var job = JsonSerializer.Deserialize<GradingJob>(delivery.Body.Span)
                    ?? throw new JsonException("Grading job was empty.");
                logger.LogInformation("Worker {Worker} grading {SubmissionId} at priority {Priority}.",
                    workerName, job.SubmissionId, job.Priority);
                var delay = configuration.GetValue("ProcessingDelaySeconds", 3);
                await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken);
                var trimmedLength = job.AnswerText.Trim().Length;
                var score = trimmedLength switch
                {
                    >= 80 => 10,
                    >= 40 => 8,
                    >= 12 => 6,
                    _ => 3
                };
                var result = new GradingResult(job.SubmissionId, score,
                    score >= 8 ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
                        : "Bai nop can bo sung lap luan va vi du cu the hon.",
                    workerName, DateTimeOffset.UtcNow);
                var resultBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(result));
                await channel.BasicPublishAsync("", "edusubmit.results", mandatory: true,
                    new BasicProperties { Persistent = true, MessageId = job.SubmissionId.ToString() },
                    resultBody, stoppingToken);
                logger.LogInformation("Worker {Worker} completed {SubmissionId} with score {Score}; ACK.",
                    workerName, job.SubmissionId, score);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Worker {Worker} failed delivery {DeliveryTag}; NACK and requeue.",
                    workerName, delivery.DeliveryTag);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true,
                    cancellationToken: stoppingToken);
            }
        };
        await channel.BasicConsumeAsync("edusubmit.grading", autoAck: false, consumer, stoppingToken);
        logger.LogInformation("Worker {Worker} is consuming edusubmit.grading.", workerName);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
