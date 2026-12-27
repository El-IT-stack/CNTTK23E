using EduSubmit.Contracts;
using Submission.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit Submission.Api",
    status = "Running",
    queue = MessagingNames.GradingQueue
}));

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.AssignmentId) ||
        string.IsNullOrWhiteSpace(request.StudentId) ||
        string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new
        {
            error = "AssignmentId, StudentId va AnswerText la bat buoc."
        });
    }

    if (request.Priority < 1 || request.Priority > 3)
    {
        return Results.BadRequest(new
        {
            error = $"Priority khong hop le ({request.Priority}). Chi chap nhan gia tri tu 1 den 3."
        });
    }

    int submissionId = store.CreateSubmission();
    var job = new GradingJobMessage(
        SubmissionId: submissionId,
        AssignmentId: request.AssignmentId.Trim(),
        StudentId: request.StudentId.Trim(),
        AnswerText: request.AnswerText,
        SubmittedAt: DateTimeOffset.UtcNow,
        Priority: request.Priority
    );

    try
    {
        await publisher.PublishGradingJobAsync(job, cancellationToken);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Khong the gui submission {SubmissionId} vao RabbitMQ.", submissionId);
        store.UpdateStatus(submissionId, "PublishFailed");
        return Results.Problem(
            title: "Khong the ket noi RabbitMQ de gui bai cham.",
            detail: ex.Message,
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    var statusUrl = $"/api/submissions/{submissionId}";
    var response = new SubmissionAcceptedResponse(
        SubmissionId: submissionId,
        Status: "Processing",
        StatusUrl: statusUrl
    );

    return Results.Accepted(statusUrl, response);
});

app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
{
    if (!store.TryGetStatus(submissionId, out var status))
    {
        return Results.NotFound(new
        {
            error = $"Khong tim thay submission {submissionId}."
        });
    }

    return Results.Ok(new SubmissionStatusResponse(submissionId, status));
});

app.Run();
