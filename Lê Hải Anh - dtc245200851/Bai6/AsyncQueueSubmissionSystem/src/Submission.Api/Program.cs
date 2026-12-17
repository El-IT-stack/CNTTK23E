using EduSubmit.Contracts;
using RabbitMQ.Client.Exceptions;
using Submission.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();
var app = builder.Build();

app.MapGet("/", () => Results.Ok(new { service = "Submission.Api", status = "running" }));
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request,
    SubmissionStore store, RabbitMqPublisher publisher, ILogger<RabbitMqPublisher> logger,
    CancellationToken cancellationToken) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId)
        || string.IsNullOrWhiteSpace(request.AnswerText))
        return Results.BadRequest(new { error = "assignmentId phai duong; studentId va answerText la bat buoc." });
    if (request.Priority is < 1 or > 3)
        return Results.BadRequest(new { error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)." });

    var id = store.CreateProcessingSubmission();
    var job = new GradingJobMessage(id, request.AssignmentId, request.StudentId.Trim(),
        request.AnswerText, DateTimeOffset.UtcNow, request.Priority);
    using var publishTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    publishTimeout.CancelAfter(TimeSpan.FromSeconds(10));
    try
    {
        await publisher.PublishAsync(job, publishTimeout.Token);
    }
    catch (Exception exception) when (exception is RabbitMQClientException or IOException
        || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
    {
        logger.LogWarning(exception, "Khong xac nhan duoc publish submission {Id}", id);
        return Results.Json(new { submissionId = id, error = "Khong xac nhan duoc gui viec vao RabbitMQ. Kiem tra broker." },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    var statusUrl = $"/api/submissions/{id}";
    return Results.Accepted(statusUrl, new SubmissionAcceptedResponse(id, "Processing", statusUrl));
});
app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.GetStatus(submissionId) is { } status
        ? Results.Ok(new SubmissionStatusResponse(submissionId, status))
        : Results.NotFound());
app.Run();
