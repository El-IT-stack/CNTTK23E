using EduSubmit.Contracts;
using Submission.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();
var app = builder.Build();

app.MapGet("/", () => Results.Ok(new { service = "Submission.Api", status = "running" }));
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request,
    SubmissionStore store, RabbitMqPublisher publisher, CancellationToken cancellationToken) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId))
        return Results.BadRequest(new { error = "assignmentId phai duong, studentId la bat buoc." });
    if (request.Priority is < 1 or > 3)
        return Results.BadRequest(new { error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)." });

    // PT1 retains the baseline behavior requested in the resubmission rubric:
    // a missing answer is queued, and the worker fails before ACK.
    var id = store.CreateProcessingSubmission();
    var job = new GradingJobMessage(id, request.AssignmentId, request.StudentId.Trim(),
        request.AnswerText, DateTimeOffset.UtcNow, request.Priority);
    using var publishTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    publishTimeout.CancelAfter(TimeSpan.FromSeconds(10));
    // PT2 lets the broker exception reach ASP.NET Core, producing HTTP 500.
    await publisher.PublishAsync(job, publishTimeout.Token);
    var statusUrl = $"/api/submissions/{id}";
    return Results.Accepted(statusUrl, new SubmissionAcceptedResponse(id, "Processing", statusUrl));
});
app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.GetStatus(submissionId) is { } status
        ? Results.Ok(new SubmissionStatusResponse(submissionId, status))
        : Results.NotFound());
app.Run();
