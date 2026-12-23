using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Submission.Api.Services;

public sealed class GradingResultListener : BackgroundService
{
    private readonly RabbitMqSubmissionService _rabbitMq;
    private readonly RabbitMqOptions _options;
    private readonly SubmissionStore _store;
    private readonly ILogger<GradingResultListener> _logger;

    public GradingResultListener(
        RabbitMqSubmissionService rabbitMq,
        IOptions<RabbitMqOptions> options,
        SubmissionStore store,
        ILogger<GradingResultListener> logger)
    {
        _rabbitMq = rabbitMq;
        _options = options.Value;
        _store = store;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var connection = await _rabbitMq.GetConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    queue: _options.ResultsQueueName,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.BasicQosAsync(0, 1, false, stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    var json = Encoding.UTF8.GetString(ea.Body.Span);
                    try
                    {
                        var result = JsonSerializer.Deserialize<GradingResultMessage>(json);
                        if (result is not null)
                        {
                            _store.MarkCompleted(result);
                            _logger.LogInformation(
                                "Updated Submission {SubmissionId} -> Completed (Score: {Score})",
                                result.SubmissionId,
                                result.Score);
                        }
                        await channel.BasicAckAsync(ea.DeliveryTag, false, stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error processing grading result message.");
                        await channel.BasicNackAsync(ea.DeliveryTag, false, false, stoppingToken);
                    }
                };

                await channel.BasicConsumeAsync(
                    queue: _options.ResultsQueueName,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "GradingResultListener reconnecting in 5s...");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}

