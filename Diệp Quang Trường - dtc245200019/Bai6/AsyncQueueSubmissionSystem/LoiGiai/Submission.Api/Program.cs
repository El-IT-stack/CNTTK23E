using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);

// Slide 51: Connection singleton giup POST 202 giam tu 10-17 ms xuong con 4-8 ms
builder.Services.AddSingleton<IConnection>(_ =>
{
    var hostName = builder.Configuration["RabbitMq:HostName"] ?? "localhost";
    var factory = new ConnectionFactory
    {
        HostName = hostName,
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
    };
    return factory.CreateConnectionAsync("Submission.Api-LoiGiai").GetAwaiter().GetResult();
});

builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => Results.Text(
    $"Submission.Api (LoiGiai - Connection Singleton) dang chay. POST /api/submissions -> RabbitMQ '{MessagingNames.GradingQueue}'",
    "text/plain"));

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId) ||
        string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new { error = "studentId va answerText la bat buoc." });
    }

    if (request.Priority is < 1 or > 3)
    {
        return Results.BadRequest(new { error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)." });
    }

    var submissionId = store.CreateProcessingSubmission();
    var job = new GradingJobMessage(
        submissionId,
        request.AssignmentId,
        request.StudentId.Trim(),
        request.AnswerText,
        DateTimeOffset.UtcNow,
        request.Priority);

    await publisher.PublishAsync(job, ct);

    return Results.Accepted(
        $"/api/submissions/{submissionId}",
        new SubmissionAcceptedResponse(
            submissionId,
            "Processing",
            $"/api/submissions/{submissionId}"));
});

app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.GetStatus(submissionId) is { } status
        ? Results.Ok(status)
        : Results.NotFound(new { error = $"Khong tim thay bai nop {submissionId}." }));

// Slide 55 & 63: Worker goi nguoc PUT /result khi cham xong de cap nhat Processing -> Graded
app.MapPut("/api/submissions/{submissionId:int}/result", (
    int submissionId,
    SubmissionResultUpdate update,
    SubmissionStore store) =>
{
    if (!store.CompleteSubmission(submissionId, update))
        return Results.NotFound(new { error = $"Khong tim thay bai nop {submissionId}." });

    return Results.Ok(store.GetStatus(submissionId));
});

app.Run();

public sealed class SubmissionStore
{
    private int _nextId = 1000;
    private readonly ConcurrentDictionary<int, SubmissionStatusResponse> _records = new();

    public int CreateProcessingSubmission()
    {
        var id = Interlocked.Increment(ref _nextId);
        _records[id] = new SubmissionStatusResponse(id, "Processing");
        return id;
    }

    public bool CompleteSubmission(int submissionId, SubmissionResultUpdate update)
    {
        if (!_records.ContainsKey(submissionId))
            return false;

        _records[submissionId] = new SubmissionStatusResponse(
            submissionId,
            "Graded",
            update.Score,
            update.Feedback,
            update.GradedBy);
        return true;
    }

    public SubmissionStatusResponse? GetStatus(int submissionId) =>
        _records.TryGetValue(submissionId, out var status) ? status : null;
}

public sealed class RabbitMqPublisher(IConnection connection)
{
    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct)
    {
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
