using EduSubmit.Contracts;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () =>
    Results.Ok(new
    {
        service = "Submission.Api",
        status = "Running"
    }));

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    CancellationToken ct) =>
{
    // Chi bat trong PT1 de tai hien loi cua ban giao trinh chua kiem tra dau vao.
    var legacyDemo = app.Configuration.GetValue<bool>("Lab:LegacyMissingAnswer");
    if (!legacyDemo && (string.IsNullOrWhiteSpace(request.StudentId) ||
        string.IsNullOrWhiteSpace(request.AnswerText)))
    {
        return Results.BadRequest(new
        {
            error = "StudentId va AnswerText la bat buoc."
        });
    }

    if (request.Priority is < 1 or > 3)
    {
        return Results.BadRequest(new
        {
            error = "Priority chi nhan gia tri tu 1 den 3."
        });
    }

    var submissionId =
        store.CreateProcessingSubmission();

    var job = new GradingJobMessage(
        submissionId,
        request.AssignmentId,
        request.StudentId,
        request.AnswerText,
        DateTimeOffset.UtcNow,
        request.Priority
    );

    await publisher.PublishAsync(job, ct);

    var statusUrl =
        $"/api/submissions/{submissionId}";

    return Results.Accepted(
        statusUrl,
        new SubmissionAcceptedResponse(
            submissionId,
            "Processing",
            statusUrl
        )
    );
});

app.MapGet("/api/submissions/{submissionId:int}",
    (int submissionId, SubmissionStore store) =>
{
    var status = store.GetStatus(submissionId);

    if (status is null)
        return Results.NotFound();

    return Results.Ok(
        new SubmissionStatusResponse(
            submissionId,
            status
        )
    );
});

app.Run();
