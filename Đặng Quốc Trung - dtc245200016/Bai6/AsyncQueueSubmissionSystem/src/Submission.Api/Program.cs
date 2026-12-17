using EduSubmit.Contracts;
using Submission.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.SingleLine = true);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit Submission API",
    status = "Running"
}));

app.MapPost(
    "/api/submissions",
    async Task<IResult> (
        SubmitAssignmentRequest request,
        SubmissionStore store,
        RabbitMqPublisher publisher,
        ILogger<Program> logger,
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

        var submissionId = store.Create();
        var statusUrl = $"/api/submissions/{submissionId}";
        var message = new GradingJobMessage(
            submissionId,
            request.AssignmentId,
            request.StudentId.Trim(),
            request.AnswerText,
            DateTimeOffset.UtcNow,
            request.Priority);

        try
        {
            await publisher.PublishAsync(message, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            store.MarkFailed(submissionId);
            logger.LogError(exception, "Khong publish duoc submission {SubmissionId}", submissionId);
            return Results.Problem(
                title: "Khong the gui bai vao RabbitMQ.",
                detail: "Bai nop chua duoc tiep nhan. Hay khoi dong broker va thu lai.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return Results.Accepted(
            statusUrl,
            new SubmissionAcceptedResponse(submissionId, "Processing", statusUrl));
    });

app.MapGet(
    "/api/submissions/{submissionId:int}",
    IResult (int submissionId, SubmissionStore store) =>
        store.TryGetStatus(submissionId, out var status)
            ? Results.Ok(new SubmissionStatusResponse(submissionId, status))
            : Results.NotFound(new { error = "Khong tim thay submission." }));

await app.RunAsync();
