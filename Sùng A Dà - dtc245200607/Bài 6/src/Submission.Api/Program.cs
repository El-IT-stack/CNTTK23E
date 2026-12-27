using EduSubmit.Contracts;
using Microsoft.AspNetCore.Diagnostics;
using Submission.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.WebHost.UseUrls(builder.Configuration["Urls"] ?? "http://localhost:5000");
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var status = exception is BadHttpRequestException badRequest ? badRequest.StatusCode : StatusCodes.Status500InternalServerError;
    app.Logger.LogError(exception, "Request failed with status {StatusCode}", status);
    context.Response.StatusCode = status;
    context.Response.ContentType = "application/json";
    await context.Response.WriteAsJsonAsync(new
    {
        error = status == StatusCodes.Status400BadRequest
            ? "Request body contains invalid JSON."
            : "Submission could not be published. Check RabbitMQ and try again."
    });
}));
app.MapGet("/", () => Results.Ok(new { service = "Submission.Api", queue = MessagingNames.GradingQueue }));
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request, SubmissionStore store,
    RabbitMqPublisher publisher, CancellationToken cancellationToken) =>
{
    if (request.AssignmentId <= 0)
        return Results.BadRequest(new { error = "assignmentId must be greater than zero." });
    if (string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText))
        return Results.BadRequest(new { error = "studentId and answerText are required." });
    if (request.Priority is < 1 or > 3)
        return Results.BadRequest(new { error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)." });

    var submissionId = store.CreateProcessingSubmission();
    var job = new GradingJobMessage(submissionId, request.AssignmentId, request.StudentId,
        request.AnswerText, DateTimeOffset.UtcNow, request.Priority);
    try
    {
        await publisher.PublishAsync(job, cancellationToken);
    }
    catch
    {
        store.Remove(submissionId);
        throw;
    }
    var statusUrl = $"/api/submissions/{submissionId}";
    return Results.Accepted(statusUrl, new SubmissionAcceptedResponse(submissionId, "Processing", statusUrl));
});
app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.GetStatus(submissionId) is { } status ? Results.Ok(status) : Results.NotFound());

app.Run();
