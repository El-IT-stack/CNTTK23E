using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

namespace Submission.Api;

public sealed class RabbitMqPublisher(
    IConfiguration configuration,
    ILogger<RabbitMqPublisher> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    public async Task PublishAsync(
        GradingJobMessage message,
        CancellationToken cancellationToken)
    {
        var timeoutSeconds = Math.Max(
            1,
            configuration.GetValue("RabbitMQ:PublishTimeoutSeconds", 5));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        await _gate.WaitAsync(timeout.Token);
        try
        {
            await EnsureConnectedAsync(timeout.Token);

            var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
            var properties = new BasicProperties
            {
                ContentType = "application/json",
                MessageId = message.SubmissionId.ToString(),
                Persistent = true
            };

            await _channel!.BasicPublishAsync(
                exchange: string.Empty,
                routingKey: MessagingNames.GradingQueue,
                mandatory: true,
                basicProperties: properties,
                body: body,
                cancellationToken: timeout.Token);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true } && _channel is { IsOpen: true })
        {
            return;
        }

        await DisposeRabbitMqAsync();

        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:HostName"] ?? "localhost",
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
        };
        _connection = await factory.CreateConnectionAsync(cancellationToken);
        var channelOptions = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);
        _channel = await _connection.CreateChannelAsync(channelOptions, cancellationToken);
        await _channel.QueueDeclareAsync(
            queue: MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);
        logger.LogInformation("Da ket noi va khai bao queue {Queue}", MessagingNames.GradingQueue);
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await DisposeRabbitMqAsync();
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private async Task DisposeRabbitMqAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
            _channel = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }
}
