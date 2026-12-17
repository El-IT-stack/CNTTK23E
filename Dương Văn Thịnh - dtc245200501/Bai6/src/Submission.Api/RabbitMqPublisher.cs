using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
public sealed class RabbitMqPublisher(IConfiguration configuration)
{
    private readonly string _hostName = configuration["RabbitMq:HostName"] ?? "localhost";
    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct)
    {
        var factory = new ConnectionFactory { HostName = _hostName };
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-max-priority"] = 3 }, cancellationToken: ct);
        var body = JsonSerializer.SerializeToUtf8Bytes(job);
        var properties = new BasicProperties { ContentType = "application/json", MessageId = job.SubmissionId.ToString(), Persistent = true, Priority = (byte)job.Priority };
        await channel.BasicPublishAsync(string.Empty, MessagingNames.GradingQueue, mandatory: false, basicProperties: properties, body: body, cancellationToken: ct);
    }
}
