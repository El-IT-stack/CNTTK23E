using System.Collections.Concurrent;
using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMq"));
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();
builder.Services.AddHostedService<GradingResultConsumer>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.Api",
    status = "running",
    message = "POST /api/submissions tra 202 Accepted va day viec vao RabbitMQ."
}));

app.MapPost("/api/submissions", async (
    SubmitSubmissionRequest? request,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    CancellationToken cancellationToken) =>
{
    if (request is null ||
        request.AssignmentId <= 0 ||
        string.IsNullOrWhiteSpace(request.StudentCode) ||
        string.IsNullOrWhiteSpace(request.RepositoryUrl))
    {
        return Results.BadRequest(new ApiError(
            "INVALID_SUBMISSION",
            "AssignmentId, studentCode va repositoryUrl khong duoc de trong."));
    }

    var submission = store.Create(
        request.AssignmentId,
        request.StudentCode.Trim(),
        request.RepositoryUrl.Trim(),
        request.AnswerText?.Trim() ?? string.Empty);

    try
    {
        await publisher.PublishAsync(
            new SubmissionJob(
                submission.Id,
                submission.AssignmentId,
                submission.StudentCode,
                submission.RepositoryUrl,
                submission.AnswerText,
                submission.ReceivedAt),
            cancellationToken);
    }
    catch (Exception exception) when (exception is not OperationCanceledException)
    {
        store.MarkFailed(submission.Id, "Khong the dua bai nop vao RabbitMQ.");
        return Results.Problem(
            title: "RabbitMQ khong san sang",
            detail: exception.Message,
            statusCode: StatusCodes.Status500InternalServerError);
    }

    return Results.Accepted(
        $"/api/submissions/{submission.Id}",
        new
        {
            submissionId = submission.Id,
            status = submission.Status,
            message = "Da nhan bai va xep vao hang doi; worker se cham o nen."
        });
});

app.MapGet("/api/submissions/{submissionId:guid}", (
    Guid submissionId,
    SubmissionStore store) =>
{
    var submission = store.Get(submissionId);
    return submission is null
        ? Results.NotFound(new ApiError("SUBMISSION_NOT_FOUND", "Khong tim thay bai nop."))
        : Results.Ok(submission);
});

app.Run();

public sealed record SubmitSubmissionRequest(
    int AssignmentId,
    string? StudentCode,
    string? RepositoryUrl,
    string? AnswerText);

public sealed record SubmissionView(
    Guid Id,
    int AssignmentId,
    string StudentCode,
    string RepositoryUrl,
    string AnswerText,
    string Status,
    int? Score,
    string? Feedback,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? GradedAt);

public sealed record ApiError(string Code, string Message);

public sealed class RabbitMqOptions
{
    public string HostName { get; init; } = "localhost";
    public string UserName { get; init; } = "guest";
    public string Password { get; init; } = "guest";
    public int Port { get; init; } = 5672;
}

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<Guid, SubmissionView> submissions = new();

    public SubmissionView Create(
        int assignmentId,
        string studentCode,
        string repositoryUrl,
        string answerText)
    {
        var submission = new SubmissionView(
            Guid.NewGuid(),
            assignmentId,
            studentCode,
            repositoryUrl,
            answerText,
            "queued",
            null,
            null,
            DateTimeOffset.UtcNow,
            null);

        submissions[submission.Id] = submission;
        return submission;
    }

    public SubmissionView? Get(Guid id)
        => submissions.TryGetValue(id, out var submission) ? submission : null;

    public void Apply(GradingResult result)
    {
        submissions.AddOrUpdate(
            result.SubmissionId,
            _ => new SubmissionView(
                result.SubmissionId,
                0,
                result.StudentCode,
                string.Empty,
                string.Empty,
                result.Status,
                result.Score,
                result.Feedback,
                result.OccurredAt,
                result.Status == "graded" ? result.OccurredAt : null),
            (_, current) => current with
            {
                Status = result.Status,
                Score = result.Score ?? current.Score,
                Feedback = result.Feedback ?? current.Feedback,
                GradedAt = result.Status == "graded" ? result.OccurredAt : current.GradedAt
            });
    }

    public void MarkFailed(Guid id, string feedback)
    {
        if (submissions.TryGetValue(id, out var current))
        {
            submissions[id] = current with { Status = "failed", Feedback = feedback };
        }
    }
}

public sealed class RabbitMqPublisher : IAsyncDisposable
{
    private readonly RabbitMqOptions options;
    private IConnection? connection;
    private IChannel? channel;

    public RabbitMqPublisher(IOptions<RabbitMqOptions> options)
    {
        this.options = options.Value;
    }

    public async Task PublishAsync(SubmissionJob job, CancellationToken cancellationToken)
    {
        var currentChannel = await GetChannelAsync(cancellationToken);
        var body = JsonSerializer.SerializeToUtf8Bytes(job);

        await currentChannel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: QueueNames.Grading,
            mandatory: false,
            basicProperties: new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json"
            },
            body: body,
            cancellationToken: cancellationToken);
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (channel is not null)
        {
            return channel;
        }

        var factory = new ConnectionFactory
        {
            HostName = options.HostName,
            Port = options.Port,
            UserName = options.UserName,
            Password = options.Password,
            AutomaticRecoveryEnabled = true
        };

        connection = await factory.CreateConnectionAsync(cancellationToken);
        channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            QueueNames.Grading,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);
        return channel;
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
    }
}

public sealed class GradingResultConsumer : BackgroundService
{
    private readonly SubmissionStore store;
    private readonly IOptions<RabbitMqOptions> options;
    private readonly ILogger<GradingResultConsumer> logger;

    public GradingResultConsumer(
        SubmissionStore store,
        IOptions<RabbitMqOptions> options,
        ILogger<GradingResultConsumer> logger)
    {
        this.store = store;
        this.options = options;
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeResultsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception,
                    "RabbitMQ chua san sang; thu lai ket noi queue ket qua sau 2 giay");
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }
    }

    private async Task ConsumeResultsAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = options.Value.HostName,
            Port = options.Value.Port,
            UserName = options.Value.UserName,
            Password = options.Value.Password,
            AutomaticRecoveryEnabled = true
        };

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(
            queue: QueueNames.Results,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            try
            {
                var result = JsonSerializer.Deserialize<GradingResult>(eventArgs.Body.Span)
                    ?? throw new JsonException("Ket qua cham bai rong.");

                store.Apply(result);
                logger.LogInformation(
                    "[Submission.Api] cap nhat {SubmissionId}: {Status}",
                    result.SubmissionId,
                    result.Status);

                await channel.BasicAckAsync(eventArgs.DeliveryTag, false, CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Khong doc duoc ket qua cham bai");
                await channel.BasicNackAsync(eventArgs.DeliveryTag, false, true, CancellationToken.None);
            }
        };

        await channel.BasicConsumeAsync(QueueNames.Results, false, consumer, stoppingToken);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
