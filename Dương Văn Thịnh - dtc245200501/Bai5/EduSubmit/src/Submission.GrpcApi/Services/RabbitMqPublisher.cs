using System.Text.Json;
using RabbitMQ.Client;

namespace Submission.GrpcApi.Services;

public sealed class RabbitMqPublisher(IConfiguration configuration) : IAsyncDisposable
{
    private readonly string _uri = configuration["RabbitMq:Uri"] ?? "amqp://guest:guest@localhost:5672/";
    private readonly string _queue = configuration["RabbitMq:GradedQueue"] ?? "edusubmit.graded";
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    public async Task PublishAsync(GradedSubmissionEvent item, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_channel is null || !_channel.IsOpen)
            {
                await DisposeConnectionAsync();
                var factory = new ConnectionFactory
                {
                    Uri = new Uri(_uri),
                    AutomaticRecoveryEnabled = true,
                    ClientProvidedName = "EduSubmit.Submission.GrpcApi"
                };
                _connection = await factory.CreateConnectionAsync(cancellationToken);
                _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);
                await _channel.QueueDeclareAsync(_queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            }

            var body = JsonSerializer.SerializeToUtf8Bytes(item);
            var properties = new BasicProperties { ContentType = "application/json", DeliveryMode = DeliveryModes.Persistent };
            await _channel.BasicPublishAsync("", _queue, mandatory: true, basicProperties: properties, body: body, cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new RabbitMqPublishException("Could not publish the grading event.", exception);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task DisposeConnectionAsync()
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

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try { await DisposeConnectionAsync(); }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }
}
