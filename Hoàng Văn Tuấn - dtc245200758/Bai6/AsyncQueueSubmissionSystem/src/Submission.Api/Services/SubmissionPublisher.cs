using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace Submission.Api.Services;

public sealed class SubmissionPublisher : IAsyncDisposable
{
    private readonly IConfiguration configuration;
    private readonly SemaphoreSlim publishLock = new(1, 1);
    private IConnection? connection;
    private IChannel? channel;

    public SubmissionPublisher(IConfiguration configuration)
    {
        this.configuration = configuration;
    }

    public async Task PublishAsync(
        Guid submissionId,
        int assignmentId,
        string studentId,
        string answerText,
        int priority,
        DateTimeOffset submittedAtUtc,
        CancellationToken cancellationToken)
    {
        await publishLock.WaitAsync(cancellationToken);
        try
        {
            await EnsureChannelAsync(cancellationToken);
            var job = new SubmissionJob(
                submissionId,
                assignmentId,
                studentId,
                answerText,
                priority,
                submittedAtUtc);
            var body = JsonSerializer.SerializeToUtf8Bytes(job);
            var properties = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                Priority = (byte)priority
            };

            await channel!.BasicPublishAsync(
                exchange: string.Empty,
                routingKey: QueueName,
                mandatory: true,
                basicProperties: properties,
                body: body,
                cancellationToken: cancellationToken);
        }
        catch (BrokerUnreachableException exception)
        {
            throw new QueueUnavailableException("Could not connect to RabbitMQ.", exception);
        }
        catch (AlreadyClosedException exception)
        {
            throw new QueueUnavailableException("RabbitMQ closed the publishing channel.", exception);
        }
        finally
        {
            publishLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (channel is not null)
        {
            await channel.DisposeAsync();
        }

        if (connection is not null)
        {
            await connection.DisposeAsync();
        }

        publishLock.Dispose();
    }

    private string QueueName =>
        configuration["RabbitMq:GradingQueue"] ?? "edusubmit.grading.jobs";

    private async Task EnsureChannelAsync(CancellationToken cancellationToken)
    {
        if (connection?.IsOpen != true)
        {
            if (channel is not null)
            {
                await channel.DisposeAsync();
                channel = null;
            }

            if (connection is not null)
            {
                await connection.DisposeAsync();
            }

            var factory = new ConnectionFactory
            {
                Uri = new Uri(
                    configuration["RabbitMq:Uri"] ?? "amqp://guest:guest@localhost:5672/"),
                AutomaticRecoveryEnabled = true
            };
            connection = await factory.CreateConnectionAsync(
                "EduSubmit.Submission.Api",
                cancellationToken);
        }

        if (channel?.IsOpen == true)
        {
            return;
        }

        if (channel is not null)
        {
            await channel.DisposeAsync();
        }

        channel = await connection!.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            cancellationToken);
        var deadLetterQueue = $"{QueueName}.dead";
        await channel.QueueDeclareAsync(
            queue: deadLetterQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-max-priority"] = 3,
                ["x-dead-letter-exchange"] = string.Empty,
                ["x-dead-letter-routing-key"] = deadLetterQueue
            },
            cancellationToken: cancellationToken);
    }
}
