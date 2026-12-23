using System.Collections.Concurrent;
using EduSubmit.Contracts;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();
builder.Services.AddHostedService<GradingResultsConsumer>();

var app = builder.Build();
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request, SubmissionStore store, RabbitMqPublisher publisher, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText))
        return Results.BadRequest(new { error = "studentId and answerText are required." });
    if (request.AssignmentId <= 0) return Results.BadRequest(new { error = "assignmentId must be greater than zero." });
    if (request.Priority is < 1 or > 3) return Results.BadRequest(new { error = "priority must be between 1 and 3." });

    var id = store.CreateId();
    var job = new GradingJobMessage(id, request.AssignmentId, request.StudentId.Trim(), request.AnswerText.Trim(), DateTimeOffset.UtcNow, request.Priority);
    store.SetStatus(id, "Processing");
    try
    {
        await publisher.PublishAsync(job, ct);
        return Results.Accepted($"/api/submissions/{id}", new SubmissionAcceptedResponse(id, "Processing", $"/api/submissions/{id}"));
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        store.SetStatus(id, "Failed");
        return Results.Problem("Could not publish the submission to the queue. Try again later.", statusCode: 503);
    }
});

app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.GetStatus(submissionId) is { } result
        ? Results.Ok(result)
        : Results.NotFound());
app.Run();

public sealed class SubmissionStore
{
    private int _nextId = 1000;
    private readonly ConcurrentDictionary<int, SubmissionStatusResponse> _statuses = new();
    public int CreateId() => Interlocked.Increment(ref _nextId);
    public void SetStatus(int id, string status) => _statuses[id] = new(id, status);
    public void SetGraded(GradingResultMessage result) =>
        _statuses[result.SubmissionId] = new(result.SubmissionId, "Completed", result.Score, result.WorkerName, result.GradedAt);
    public SubmissionStatusResponse? GetStatus(int id) => _statuses.TryGetValue(id, out var value) ? value : null;
}
