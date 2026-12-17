using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.Api",
    submissionsEndpoint = "/api/submissions",
    statusEndpoint = "/api/submissions/{submissionId}"
}));

app.MapPost("/api/submissions",
    async Task<IResult> (
        SubmitAssignmentRequest request,
        SubmissionStore store,
        RabbitMqPublisher publisher,
        CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId) ||
        string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new
        {
            error = "studentId va answerText la bat buoc."
        });
    }

    if (request.Priority is < 1 or > 3)
    {
        return Results.BadRequest(new
        {
            error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."
        });
    }

    var submissionId = store.CreateProcessingSubmission();
    var job = new GradingJobMessage(
        submissionId,
        request.AssignmentId,
        request.StudentId,
        request.AnswerText,
        DateTimeOffset.UtcNow,
        request.Priority);

    await publisher.PublishAsync(job, cancellationToken);

    var response = new SubmissionAcceptedResponse(
        submissionId,
        "Processing",
        $"/api/submissions/{submissionId}");

    return Results.Accepted(response.StatusUrl, response);
});

app.MapGet("/api/submissions/{submissionId:int}",
    (int submissionId, SubmissionStore store) =>
        store.GetStatus(submissionId) is { } status
            ? Results.Ok(status)
            : Results.NotFound());

app.MapPut("/api/submissions/{submissionId:int}/result",
    (int submissionId, SubmissionResultRequest request, SubmissionStore store) =>
    {
        if (submissionId != request.SubmissionId)
        {
            return Results.BadRequest(new { error = "submissionId khong khop." });
        }

        store.MarkGraded(submissionId, request.Score, request.GradedBy);
        return Results.Ok(store.GetStatus(submissionId));
    });

app.Run();

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, SubmissionStatusResponse> _statuses = new();
    private int _nextSubmissionId = 1000;

    public int CreateProcessingSubmission()
    {
        var submissionId = Interlocked.Increment(ref _nextSubmissionId);
        _statuses[submissionId] = new SubmissionStatusResponse(submissionId, "Processing");
        return submissionId;
    }

    public SubmissionStatusResponse? GetStatus(int submissionId) =>
        _statuses.TryGetValue(submissionId, out var status) ? status : null;

    public void MarkGraded(int submissionId, int score, string gradedBy)
    {
        _statuses[submissionId] = new SubmissionStatusResponse(
            submissionId,
            "Graded",
            score,
            gradedBy);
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
        var factory = new ConnectionFactory { HostName = _hostName };
        await using var connection =
            await factory.CreateConnectionAsync(cancellationToken);
        await using var channel =
            await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);

        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job));
        var properties = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(),
            Persistent = true
        };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: MessagingNames.GradingQueue,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);
    }
}
