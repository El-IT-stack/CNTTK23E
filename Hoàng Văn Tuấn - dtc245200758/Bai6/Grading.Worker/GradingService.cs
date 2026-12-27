using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Grading.Worker;

public sealed class GradingService(
    IConfiguration configuration,
    ILogger<GradingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var gradingQueue = configuration["RabbitMq:GradingQueue"] ?? "edusubmit.grading.jobs";
        var resultQueue = configuration["RabbitMq:ResultQueue"] ?? "edusubmit.grading.results";
        var factory = new ConnectionFactory
        {
            Uri = new Uri(configuration["RabbitMq:Uri"] ?? "amqp://guest:guest@localhost:5672/"),
            AutomaticRecoveryEnabled = true
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await factory.CreateConnectionAsync(
                    "EduSubmit.Grading.Worker",
                    stoppingToken);
                await using var consumerChannel = await connection.CreateChannelAsync(
                    cancellationToken: stoppingToken);
                await using var resultChannel = await connection.CreateChannelAsync(
                    new CreateChannelOptions(
                        publisherConfirmationsEnabled: true,
                        publisherConfirmationTrackingEnabled: true),
                    stoppingToken);
                await DeclareQueuesAsync(
                    consumerChannel,
                    gradingQueue,
                    stoppingToken);
                var deadLetterResultQueue = $"{resultQueue}.dead";
                await resultChannel.QueueDeclareAsync(
                    queue: deadLetterResultQueue,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: stoppingToken);
                await resultChannel.QueueDeclareAsync(
                    queue: resultQueue,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: new Dictionary<string, object?>
                    {
                        ["x-dead-letter-exchange"] = string.Empty,
                        ["x-dead-letter-routing-key"] = deadLetterResultQueue
                    },
                    cancellationToken: stoppingToken);
                await consumerChannel.BasicQosAsync(
                    prefetchSize: 0,
                    prefetchCount: 1,
                    global: false,
                    cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(consumerChannel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    try
                    {
                        var job = JsonSerializer.Deserialize<SubmissionJob>(delivery.Body.Span)
                            ?? throw new InvalidDataException("Submission job body is empty.");
                        if (delivery.Redelivered)
                        {
                            logger.LogWarning(
                                "GIAO LAI submission {SubmissionId}",
                                job.SubmissionId);
                        }
                        if (job.Priority is < 1 or > 3)
                        {
                            throw new InvalidDataException(
                                $"Submission {job.SubmissionId} has invalid priority {job.Priority}.");
                        }

                        if (string.IsNullOrWhiteSpace(job.AnswerText))
                        {
                            throw new InvalidDataException(
                                $"Submission {job.SubmissionId} is missing answerText.");
                        }

                        logger.LogInformation(
                            "Grading submission {SubmissionId} for {StudentId} at priority {Priority}",
                            job.SubmissionId,
                            job.StudentId,
                            job.Priority);

                        var delayMilliseconds =
                            configuration.GetValue<int?>("RabbitMq:TestDelayMilliseconds")
                            ?? Math.Min(job.AnswerText.Length * 20, 2000);
                        await Task.Delay(
                            TimeSpan.FromMilliseconds(delayMilliseconds),
                            stoppingToken);
                        var score = job.AnswerText.Trim().Length switch
                        {
                            >= 80 => 10,
                            >= 40 => 8,
                            >= 12 => 6,
                            _ => 3
                        };
                        var result = new GradingResult(
                            job.SubmissionId,
                            score,
                            score >= 8
                                ? "Clear answer with sufficient detail."
                                : "Add more reasoning and concrete examples.",
                            job.Priority,
                            DateTimeOffset.UtcNow);
                        var resultBody = JsonSerializer.SerializeToUtf8Bytes(result);
                        await resultChannel.BasicPublishAsync(
                            exchange: string.Empty,
                            routingKey: resultQueue,
                            mandatory: true,
                            basicProperties: new BasicProperties
                            {
                                Persistent = true,
                                ContentType = "application/json"
                            },
                            body: resultBody,
                            cancellationToken: stoppingToken);
                        await consumerChannel.BasicAckAsync(
                            delivery.DeliveryTag,
                            multiple: false,
                            cancellationToken: stoppingToken);
                        logger.LogInformation(
                            "Graded submission {SubmissionId}: {Score}/10",
                            job.SubmissionId,
                            score);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                    }
                    catch (InvalidDataException exception)
                        when (exception.Message.Contains(
                            "missing answerText",
                            StringComparison.Ordinal))
                    {
                        logger.LogError(
                            exception,
                            "Submission is missing answerText; leaving delivery unacked for PT1");
                    }
                    catch (Exception exception)
                    {
                        logger.LogError(
                            exception,
                            "Grading failed; moving delivery to dead-letter queue");
                        await consumerChannel.BasicNackAsync(
                            delivery.DeliveryTag,
                            multiple: false,
                            requeue: false,
                            cancellationToken: stoppingToken);
                    }
                };

                await consumerChannel.BasicConsumeAsync(
                    queue: gradingQueue,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);
                logger.LogInformation("Consuming grading queue {QueueName}", gradingQueue);
                await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "RabbitMQ connection failed; retrying in five seconds");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private static async Task DeclareQueuesAsync(
        IChannel channel,
        string gradingQueue,
        CancellationToken cancellationToken)
    {
        var deadLetterQueue = $"{gradingQueue}.dead";
        await channel.QueueDeclareAsync(
            queue: deadLetterQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: gradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-max-priority"] = 3,
                ["x-dead-letter-exchange"] = string.Empty,
                ["x-dead-letter-routing-key"] = deadLetterQueue
            },
            cancellationToken: cancellationToken);
    }
}
