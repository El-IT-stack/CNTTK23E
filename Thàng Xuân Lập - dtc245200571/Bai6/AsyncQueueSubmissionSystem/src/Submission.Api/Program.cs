using System.Text;
using EduSubmit.Contracts;
using Submission.Api;

Console.OutputEncoding = Encoding.UTF8;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.Api",
    status = "running",
    queue = MessagingNames.GradingQueue
}));

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    CancellationToken ct) =>
{
    if (request.AssignmentId <= 0)
    {
        return Results.BadRequest(new { error = "assignmentId phai lon hon 0." });
    }

    if (string.IsNullOrWhiteSpace(request.StudentId) ||
        string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new { error = "studentId va answerText la bat buoc." });
    }

    if (request.Priority is < 1 or > 3)
    {
        return Results.BadRequest(new { error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)." });
    }

    // 1. Cap ma bai nop trang thai Processing
    var submissionId = store.CreateProcessingSubmission();
    var job = new GradingJobMessage(
        SubmissionId: submissionId,
        AssignmentId: request.AssignmentId,
        StudentId: request.StudentId.Trim(),
        AnswerText: request.AnswerText.Trim(),
        SubmittedAt: DateTimeOffset.UtcNow,
        Priority: request.Priority);

    try
    {
        // 2. Day cong viec vao hang doi RabbitMQ (khong cho cham bai)
        await publisher.PublishAsync(job, ct);
    }
    catch
    {
        store.Remove(submissionId);
        throw;
    }

    // 3. Tra ve 202 Accepted ngay kem statusUrl
    return Results.Accepted(
        $"/api/submissions/{submissionId}",
        new SubmissionAcceptedResponse(submissionId, "Processing", $"/api/submissions/{submissionId}"));
});

app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.GetStatus(submissionId) is { } status
        ? Results.Ok(new SubmissionStatusResponse(submissionId, status))
        : Results.NotFound());

app.Run();
