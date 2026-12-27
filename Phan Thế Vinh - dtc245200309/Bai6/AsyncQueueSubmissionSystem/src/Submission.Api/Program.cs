using EduSubmit.Contracts;
using Microsoft.Extensions.Options;
using Submission.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<RabbitMqOptions>(
    builder.Configuration.GetSection(RabbitMqOptions.SectionName));

builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqSubmissionService>();
builder.Services.AddHostedService<GradingResultListener>();

var app = builder.Build();

app.MapGet("/", (IOptions<RabbitMqOptions> options) => Results.Ok(new
{
    service = "Submission.Api",
    status = "Running",
    queue = options.Value.JobsQueueName,
    resultsQueue = options.Value.ResultsQueueName
}));

app.MapGet("/health", async (
    RabbitMqSubmissionService rabbitMq,
    IOptions<RabbitMqOptions> options,
    CancellationToken ct) =>
{
    try
    {
        var conn = await rabbitMq.GetConnectionAsync(ct);
        return Results.Ok(new
        {
            status = conn.IsOpen ? "Healthy" : "Degraded",
            rabbitmq = conn.IsOpen ? "Connected" : "Disconnected",
            host = options.Value.HostName,
            port = options.Value.Port,
            jobsQueue = options.Value.JobsQueueName
        });
    }
    catch (Exception ex)
    {
        return Results.Problem(
            title: "RabbitMQ unavailable",
            detail: ex.Message,
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapPost("/api/submissions", async (
    CreateSubmissionRequest request,
    SubmissionStore store,
    RabbitMqSubmissionService rabbitMq,
    CancellationToken ct) =>
{
    var errors = new Dictionary<string, string[]>();

    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        errors["studentId"] = ["studentId is required and cannot be empty."];
    }

    if (string.IsNullOrWhiteSpace(request.AnswerText))
    {
        errors["answerText"] = ["answerText is required and cannot be empty."];
    }

    if (request.Priority < 1 || request.Priority > 3)
    {
        errors["priority"] = ["priority must be between 1 and 3."];
    }

    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors, statusCode: StatusCodes.Status400BadRequest);
    }

    var job = new GradingJobMessage(
        SubmissionId: Guid.NewGuid(),
        StudentId: request.StudentId!.Trim(),
        AssignmentId: string.IsNullOrWhiteSpace(request.AssignmentId) ? "BT6" : request.AssignmentId.Trim(),
        AnswerText: request.AnswerText!.Trim(),
        Priority: request.Priority,
        SubmittedAtUtc: DateTimeOffset.UtcNow);

    store.AddQueued(job);
    await rabbitMq.EnqueueGradingJobAsync(job, ct);

    return Results.Accepted($"/api/submissions/{job.SubmissionId}", new
    {
        submissionId = job.SubmissionId,
        studentId = job.StudentId,
        assignmentId = job.AssignmentId,
        priority = job.Priority,
        status = "Queued",
        submittedAtUtc = job.SubmittedAtUtc
    });
});

app.MapGet("/api/submissions/{id:guid}", (Guid id, SubmissionStore store) =>
{
    return store.TryGet(id, out var status) && status is not null
        ? Results.Ok(status)
        : Results.NotFound(new { error = $"Submission '{id}' not found." });
});

app.Run();
