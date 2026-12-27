using EduSubmit.Contracts;
using RabbitMQ.Client;
using System.Text;
using System.Text.Json;

public sealed class RabbitMqPublisher(
    IConfiguration configuration)
{
    private readonly string _hostName =
        configuration["RabbitMq:HostName"] ?? "localhost";

    public async Task PublishAsync(
        GradingJobMessage job,
        CancellationToken ct)
    {
        var factory = new ConnectionFactory
        {
            HostName = _hostName,
            Port = configuration.GetValue<int>("RabbitMq:Port", 5672)
        };

        await using var connection =
            await factory.CreateConnectionAsync(ct);

        await using var channel =
            await connection.CreateChannelAsync(
                cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: (configuration["RabbitMq:QueueName"] ?? MessagingNames.GradingQueue),
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: ct
        );

        var body = Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(job)
        );

        var props = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(),
            Persistent = true
        };

        await channel.BasicPublishAsync(
            string.Empty,
            (configuration["RabbitMq:QueueName"] ?? MessagingNames.GradingQueue),
            false,
            props,
            body,
            ct
        );
    }
}
