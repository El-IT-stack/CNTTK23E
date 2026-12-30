using EduSubmit.Contracts;
using Submission.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => $"Submission.Api (Bai 7) {StudentInfo.Tag} dang chay.");

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    CancellationToken cancellationToken) =>
{
    if (request.AssignmentId <= 0
        || string.IsNullOrWhiteSpace(request.StudentId)
        || string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new
        {
            error = "assignmentId, studentId va answerText la bat buoc."
        });
    }

    var submissionId = store.CreateProcessing();
    var job = new GradingJobMessage(
        submissionId,
        request.AssignmentId,
        request.StudentId,
        request.AnswerText,
        DateTimeOffset.UtcNow);

    await publisher.PublishAsync(job, cancellationToken);

    var statusUrl = $"/api/submissions/{submissionId}";
    return Results.Accepted(
        statusUrl,
        new SubmissionAcceptedResponse(submissionId, "Processing", statusUrl));
});

app.MapGet("/api/submissions/{submissionId:int}", (
    int submissionId,
    SubmissionStore store) =>
    store.TryGetStatus(submissionId, out var status)
        ? (IResult)Results.Ok(new SubmissionStatusResponse(submissionId, status))
        : Results.NotFound());

app.Run();
