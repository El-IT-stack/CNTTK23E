using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

public sealed class RabbitMqPublisher(IConfiguration config) : IAsyncDisposable
{
    private readonly ConnectionFactory factory = new() {
        HostName = config["RabbitMQ:HostName"] ?? "localhost",
        Port = config.GetValue("RabbitMQ:Port", 25673),
        AutomaticRecoveryEnabled = false
    };
    private readonly SemaphoreSlim gate = new(1);
    private IConnection? connection;

    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct)
    {
        IConnection active;
        await gate.WaitAsync(ct);
        try
        {
            if (connection is not { IsOpen: true })
            {
                if (connection != null) await connection.DisposeAsync();
                connection = await factory.CreateConnectionAsync(ct);
            }
            active = connection;
        }
        finally { gate.Release(); }

        await using var channel = await active.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        const string queue = MessagingNames.GradingQueue;
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        var props = new BasicProperties {
            Persistent = true, ContentType = "application/json", MessageId = job.SubmissionId.ToString()
        };
        await channel.BasicPublishAsync("", queue, true, props, JsonSerializer.SerializeToUtf8Bytes(job), ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (connection != null) await connection.DisposeAsync();
        gate.Dispose();
    }
}
