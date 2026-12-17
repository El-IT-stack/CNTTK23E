using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Submission.Api.Services;

public sealed class RabbitMqSubmissionService : IAsyncDisposable
{
    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqSubmissionService> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _connection;

    public RabbitMqSubmissionService(
        IOptions<RabbitMqOptions> options,
        ILogger<RabbitMqSubmissionService> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IConnection> GetConnectionAsync(CancellationToken ct = default)
    {
        if (_connection is { IsOpen: true })
        {
            return _connection;
        }

        await _lock.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true })
            {
                return _connection;
            }

            if (_connection is not null)
            {
                await _connection.DisposeAsync();
            }

            var factory = new ConnectionFactory
            {
                HostName = _options.HostName,
                Port = _options.Port,
                VirtualHost = _options.VirtualHost,
                UserName = _options.UserName,
                Password = _options.Password,
                AutomaticRecoveryEnabled = true
            };

            _connection = await factory.CreateConnectionAsync(ct);
            return _connection;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task EnqueueGradingJobAsync(GradingJobMessage job, CancellationToken ct = default)
    {
        var connection = await GetConnectionAsync(ct);
        var channelOptions = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);

        await using var channel = await connection.CreateChannelAsync(channelOptions, ct);

        await channel.QueueDeclareAsync(
            queue: _options.JobsQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: ct);

        var body = JsonSerializer.SerializeToUtf8Bytes(job);
        var props = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(),
            Priority = (byte)job.Priority
        };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: _options.JobsQueueName,
            mandatory: true,
            basicProperties: props,
            body: body,
            cancellationToken: ct);

        _logger.LogInformation(
            "Enqueued Submission {SubmissionId} (Student: {StudentId}, Priority: {Priority}) to '{Queue}'",
            job.SubmissionId,
            job.StudentId,
            job.Priority,
            _options.JobsQueueName);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }
        _lock.Dispose();
    }
}

