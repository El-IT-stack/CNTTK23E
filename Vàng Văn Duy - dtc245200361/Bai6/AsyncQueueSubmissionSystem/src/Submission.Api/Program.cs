using System.Collections.Concurrent;
using EduSubmit.Contracts;
using Submission.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<GradingJobPublisher>();
builder.Services.AddHostedService<GradingResultConsumer>();
builder.Services.AddOpenApi();

var app = builder.Build();
app.MapGet("/", () => Results.Ok(new { service = "EduSubmit Submission API", status = "running" }));
app.MapGet("/api/submissions/{id:guid}", (Guid id, SubmissionStore store) =>
    store.TryGet(id, out var status) ? Results.Ok(status) : Results.NotFound(new { error = "Submission not found." }));

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    SubmissionStore store,
    GradingJobPublisher publisher,
    HttpContext context,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    if (request.AssignmentId <= 0)
        return Results.BadRequest(new { error = "assignmentId must be greater than zero." });
    if (string.IsNullOrWhiteSpace(request.StudentId))
        return Results.BadRequest(new { error = "studentId is required." });
    if (string.IsNullOrWhiteSpace(request.AnswerText))
        return Results.BadRequest(new { error = "answerText is required." });
    if (request.Priority is < 1 or > 3)
        return Results.BadRequest(new { error = "priority must be between 1 and 3." });

    var now = DateTimeOffset.UtcNow;
    var job = new GradingJob(Guid.NewGuid(), request.AssignmentId, request.StudentId.Trim(),
        request.AnswerText.Trim(), request.Priority, now);
    store.Add(new SubmissionStatus(job.SubmissionId, "queued", null, null, null, job.Priority, now, null));
    try
    {
        await publisher.PublishAsync(job, cancellationToken);
    }
    catch (Exception exception) when (exception is not OperationCanceledException)
    {
        store.Remove(job.SubmissionId);
        logger.LogError(exception, "Could not enqueue submission {SubmissionId}.", job.SubmissionId);
        return Results.Problem(
            title: "Grading queue unavailable",
            detail: "The submission could not be queued. Please retry later.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    var statusUrl = $"/api/submissions/{job.SubmissionId}";
    context.Response.Headers.Location = statusUrl;
    return Results.Accepted(statusUrl, new
    {
        submissionId = job.SubmissionId,
        status = "queued",
        priority = job.Priority,
        statusUrl
    });
});

app.MapOpenApi();
app.Run();

public partial class Program;
