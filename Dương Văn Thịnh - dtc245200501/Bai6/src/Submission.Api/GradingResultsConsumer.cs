using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

public sealed class GradingResultsConsumer(
    ILogger<GradingResultsConsumer> logger,
    IConfiguration configuration,
    SubmissionStore store) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory { HostName = configuration["RabbitMq:HostName"] ?? "localhost" };
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(MessagingNames.ResultsQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: null, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            try
            {
                var result = JsonSerializer.Deserialize<GradingResultMessage>(ea.Body.Span)
                    ?? throw new InvalidDataException("Result body is empty.");
                store.SetGraded(result);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not handle grading result; requeueing it.");
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
            }
        };
        await channel.BasicConsumeAsync(MessagingNames.ResultsQueue, autoAck: false, consumer, stoppingToken);
        logger.LogInformation("Listening for grading results on {Queue}.", MessagingNames.ResultsQueue);
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
