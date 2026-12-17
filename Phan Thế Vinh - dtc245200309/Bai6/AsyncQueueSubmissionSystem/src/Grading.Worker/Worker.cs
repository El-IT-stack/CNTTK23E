using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Grading.Worker;

public sealed class Worker : BackgroundService
{
    private readonly RabbitMqOptions _options;
    private readonly ILogger<Worker> _logger;

    public Worker(IOptions<RabbitMqOptions> options, ILogger<Worker> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = _options.HostName,
            Port = _options.Port,
            VirtualHost = _options.VirtualHost,
            UserName = _options.UserName,
            Password = _options.Password,
            AutomaticRecoveryEnabled = true
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    queue: _options.JobsQueueName,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    queue: _options.ResultsQueueName,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    var json = Encoding.UTF8.GetString(ea.Body.Span);
                    try
                    {
                        var job = JsonSerializer.Deserialize<GradingJobMessage>(json);
                        if (job is null)
                        {
                            _logger.LogWarning("Received null grading job payload. Sending NACK (requeue: false).");
                            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                            return;
                        }

                        _logger.LogInformation(
                            "Grading Submission {SubmissionId} (Student: {StudentId}, Priority: {Priority})...",
                            job.SubmissionId,
                            job.StudentId,
                            job.Priority);

                        // Simulate grading workload
                        await Task.Delay(2000, stoppingToken);

                        var score = Math.Clamp(60 + (job.AnswerText.Length % 41), 0, 100);
                        var result = new GradingResultMessage(
                            SubmissionId: job.SubmissionId,
                            StudentId: job.StudentId,
                            Priority: job.Priority,
                            Score: score,
                            Feedback: score >= 80 ? "Good work" : "Acceptable",
                            GradedAtUtc: DateTimeOffset.UtcNow);

                        var resultBytes = JsonSerializer.SerializeToUtf8Bytes(result);
                        var props = new BasicProperties
                        {
                            Persistent = true,
                            ContentType = "application/json",
                            MessageId = result.SubmissionId.ToString()
                        };

                        await channel.BasicPublishAsync(
                            exchange: string.Empty,
                            routingKey: _options.ResultsQueueName,
                            mandatory: false,
                            basicProperties: props,
                            body: resultBytes,
                            cancellationToken: stoppingToken);

                        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);

                        _logger.LogInformation(
                            "Completed & ACKed Submission {SubmissionId} (Score: {Score})",
                            job.SubmissionId,
                            score);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error grading submission. Sending NACK (requeue: false).");
                        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                    }
                };

                await channel.BasicConsumeAsync(
                    queue: _options.JobsQueueName,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                _logger.LogInformation(
                    "Grading.Worker listening on '{Queue}' (prefetch=1, autoAck=false)",
                    _options.JobsQueueName);

                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "RabbitMQ connection error in Grading.Worker. Retrying in 5s...");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}
