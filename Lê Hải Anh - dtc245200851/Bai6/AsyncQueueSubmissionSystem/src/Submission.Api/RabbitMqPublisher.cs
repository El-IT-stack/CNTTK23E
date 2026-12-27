using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

namespace Submission.Api;

public sealed class RabbitMqPublisher(IConfiguration configuration) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private IConnection? connection;
    private IChannel? channel;

    public async Task PublishAsync(GradingJobMessage job, CancellationToken cancellationToken)
    {
        // A channel is shared only while holding the gate, including publisher confirms.
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (connection is null || !connection.IsOpen || channel is null || !channel.IsOpen)
            {
                if (channel is not null) await channel.DisposeAsync();
                if (connection is not null) await connection.DisposeAsync();
                var factory = new ConnectionFactory
                {
                    HostName = configuration["RabbitMq:HostName"] ?? "localhost",
                    Port = configuration.GetValue("RabbitMq:Port", 5672),
                    RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
                    AutomaticRecoveryEnabled = false
                };
                // A failed connection is rebuilt on the next publish, under the same gate.
                connection = await factory.CreateConnectionAsync(cancellationToken);
                channel = await connection.CreateChannelAsync(
                    new CreateChannelOptions(publisherConfirmationsEnabled: true,
                        publisherConfirmationTrackingEnabled: true), cancellationToken);
                await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true,
                    exclusive: false, autoDelete: false, arguments: null, cancellationToken: cancellationToken);
            }
            await channel.BasicPublishAsync(string.Empty, MessagingNames.GradingQueue, mandatory: true,
                basicProperties: new BasicProperties
                {
                    ContentType = "application/json", MessageId = job.SubmissionId.ToString(), Persistent = true
                }, body: JsonSerializer.SerializeToUtf8Bytes(job), cancellationToken: cancellationToken);
        }
        finally { gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try
        {
            if (channel is not null) await channel.DisposeAsync();
            if (connection is not null) await connection.DisposeAsync();
        }
        finally { gate.Release(); }
    }
}
