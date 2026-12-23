using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

namespace Submission.Api;

public sealed class RabbitMqPublisher(IConfiguration configuration, ILogger<RabbitMqPublisher> logger) : IAsyncDisposable
{
    private readonly string _hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName")
        ?? configuration["RabbitMq:HostName"] ?? "localhost";
    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private IConnection? _connection;

    public async Task PublishAsync(GradingJobMessage job, CancellationToken cancellationToken)
    {
        var connection = await GetConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true, exclusive: false,
            autoDelete: false, arguments: null, cancellationToken: cancellationToken);
        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job));
        var properties = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(),
            Persistent = true
        };
        await channel.BasicPublishAsync(string.Empty, MessagingNames.GradingQueue, false,
            properties, body, cancellationToken);
        logger.LogInformation("Published submission {SubmissionId} to {Queue}", job.SubmissionId, MessagingNames.GradingQueue);
    }

    private async Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true }) return _connection;
        await _connectionLock.WaitAsync(cancellationToken);
        try
        {
            if (_connection is not { IsOpen: true })
            {
                if (_connection is not null) await _connection.DisposeAsync();
                var factory = new ConnectionFactory
                {
                    HostName = _hostName,
                    AutomaticRecoveryEnabled = true,
                    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
                };
                _connection = await factory.CreateConnectionAsync("Submission.Api", cancellationToken);
            }
            return _connection;
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
        _connectionLock.Dispose();
    }
}
