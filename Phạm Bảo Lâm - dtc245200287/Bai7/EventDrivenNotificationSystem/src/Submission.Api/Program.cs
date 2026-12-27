using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () =>
    $"Submission.Api (Bai 7) {StudentInfo.Tag} dang chay.");

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    CancellationToken cancellationToken) =>
{
    var submissionId = store.CreateProcessingSubmission();

    var job = new GradingJobMessage(
        submissionId,
        request.AssignmentId,
        request.StudentId,
        request.AnswerText,
        DateTimeOffset.UtcNow
    );

    await publisher.PublishAsync(job, cancellationToken);

    app.Logger.LogInformation(
        "{Tag} Nhan bai {SubmissionId}, da day job vao hang doi",
        StudentInfo.Tag,
        submissionId
    );

    var statusUrl = $"/api/submissions/{submissionId}";

    return Results.Accepted(
        statusUrl,
        new SubmissionAcceptedResponse(
            submissionId,
            "Processing",
            statusUrl
        )
    );
});

app.MapGet("/api/submissions/{submissionId:int}", (
    int submissionId,
    SubmissionStore store) =>
{
    var status = store.GetStatus(submissionId);

    return status is null
        ? Results.NotFound()
        : Results.Ok(
            new SubmissionStatusResponse(submissionId, status)
        );
});

app.Run();

public sealed class SubmissionStore
{
    private int _nextSubmissionId = StudentInfo.SubmissionIdBase;

    private readonly ConcurrentDictionary<int, string> _statuses = new();

    public int CreateProcessingSubmission()
    {
        var submissionId = Interlocked.Increment(ref _nextSubmissionId);

        _statuses[submissionId] = "Processing";

        return submissionId;
    }

    public string? GetStatus(int submissionId)
    {
        return _statuses.GetValueOrDefault(submissionId);
    }
}

public sealed class RabbitMqPublisher(IConfiguration configuration)
{
    private readonly string _hostName =
        configuration["RabbitMq:HostName"] ?? "localhost";

    public async Task PublishAsync(
        GradingJobMessage job,
        CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory
        {
            HostName =
                Environment.GetEnvironmentVariable("RabbitMQ__HostName")
                ?? _hostName,

            UserName =
                Environment.GetEnvironmentVariable("RabbitMQ__UserName")
                ?? "guest",

            Password =
                Environment.GetEnvironmentVariable("RabbitMQ__Password")
                ?? "guest",

            ClientProvidedName = $"Submission.Api-{StudentInfo.Mssv}"
        };

        await using var connection =
            await factory.CreateConnectionAsync(cancellationToken);

        await using var channel =
            await connection.CreateChannelAsync(
                cancellationToken: cancellationToken
            );

        await channel.QueueDeclareAsync(
            queue: MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken
        );

        var body = Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(job)
        );

        var properties = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(
                CultureInfo.InvariantCulture
            ),
            Persistent = true
        };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: MessagingNames.GradingQueue,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken
        );
        await channel.ExchangeDeclareAsync(
            exchange: MessagingNames.SubmissionEventsExchange,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken
        );

        var receivedEvent = new SubmissionReceivedEvent(
            job.SubmissionId,
            job.AssignmentId,
            job.StudentId,
            job.SubmittedAt
        );

        var eventBody = Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(receivedEvent)
        );

        var eventProperties = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(
                CultureInfo.InvariantCulture
            ),
            Type = nameof(SubmissionReceivedEvent),
            Persistent = true
        };

        await channel.BasicPublishAsync(
            exchange: MessagingNames.SubmissionEventsExchange,
            routingKey: MessagingNames.SubmissionReceivedRoutingKey,
            mandatory: false,
            basicProperties: eventProperties,
            body: eventBody,
            cancellationToken: cancellationToken);
    }
}

