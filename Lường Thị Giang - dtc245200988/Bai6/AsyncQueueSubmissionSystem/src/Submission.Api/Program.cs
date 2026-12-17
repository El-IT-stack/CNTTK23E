using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapPost("/api/submissions", async (
    HttpContext httpContext,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    CancellationToken ct) =>
{
    SubmitAssignmentRequest? request;
    try
    {
        request = await httpContext.Request.ReadFromJsonAsync<SubmitAssignmentRequest>(cancellationToken: ct);
    }
    catch (JsonException)
    {
        return Results.BadRequest(new { error = "JSON khong hop le." });
    }

    if (request is null)
    {
        return Results.BadRequest(new { error = "Body khong duoc de trong." });
    }

    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new { error = "Thieu hoac sai assignmentId, studentId, answerText." });
    }

    var priority = request.Priority == 0 ? 1 : request.Priority;
    if (priority is < 1 or > 3)
    {
        return Results.BadRequest(new { error = "Priority phai nam trong khoang 1..3." });
    }

    var submissionId = store.CreateSubmission(priority);
    var statusUrl = $"/api/submissions/{submissionId}";

    var job = new GradingJobMessage(
        SubmissionId: submissionId,
        AssignmentId: request.AssignmentId,
        StudentId: request.StudentId.Trim(),
        AnswerText: request.AnswerText,
        SubmittedAtUtc: DateTimeOffset.UtcNow,
        Priority: priority);

    await publisher.PublishAsync(job, ct);

    return Results.Accepted(
        statusUrl,
        new SubmissionCreatedResponse(
            SubmissionId: submissionId,
            Status: "Processing",
            StatusUrl: statusUrl));
});

app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
{
    var item = store.Get(submissionId);
    return item is null ? Results.NotFound() : Results.Ok(item);
});

app.Run();

public sealed class SubmissionStore
{
    private int _nextId = 1000;
    private readonly ConcurrentDictionary<int, SubmissionStatusResponse> _items = new();

    public int CreateSubmission(int priority)
    {
        var id = Interlocked.Increment(ref _nextId);
        _items[id] = new SubmissionStatusResponse(
            SubmissionId: id,
            Status: "Processing",
            Score: null,
            GradedBy: null,
            Priority: priority);
        return id;
    }

    public SubmissionStatusResponse? Get(int id) =>
        _items.TryGetValue(id, out var item) ? item : null;
}

public sealed class RabbitMqPublisher(IConfiguration configuration)
{
    private readonly string _hostName = configuration["RabbitMq:HostName"] ?? "localhost";

    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct)
    {
        var factory = new ConnectionFactory { HostName = _hostName };
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: ct);

        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job));
        var props = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(),
            Persistent = true
        };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: MessagingNames.GradingQueue,
            mandatory: false,
            basicProperties: props,
            body: body,
            cancellationToken: ct);
    }
}