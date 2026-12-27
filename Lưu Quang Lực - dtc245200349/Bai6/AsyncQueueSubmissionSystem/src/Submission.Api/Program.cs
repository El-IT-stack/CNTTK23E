using System.Collections.Concurrent;
using EduSubmit.Contracts;
using RabbitMQ.Client.Exceptions;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<RabbitMqPublisher>();
var app = builder.Build();
bool lab = app.Configuration["BAI6_LAB"] == "1";
var statuses = new ConcurrentDictionary<int, string>();
int sequence = 1000;
app.MapGet("/", () => Results.Ok(new { service = "EduSubmit", queue = MessagingNames.GradingQueue }));
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request, RabbitMqPublisher publisher, CancellationToken ct) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId) ||
        (!lab && string.IsNullOrWhiteSpace(request.AnswerText)))
        return Results.BadRequest(new { error = "Can assignmentId > 0, studentId va answerText." });
    if (request.Priority is < 1 or > 3)
        return Results.BadRequest(new { error = "Priority chi nhan 1..3" });
    int id = Interlocked.Increment(ref sequence);
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(TimeSpan.FromSeconds(6));
    try
    {
        await publisher.PublishAsync(new(id, request.AssignmentId, request.StudentId,
            request.AnswerText, DateTimeOffset.UtcNow, request.Priority), timeout.Token);
    }
    catch (Exception ex) when (ex is BrokerUnreachableException or OperationCanceledException
        or IOException or TimeoutException or OperationInterruptedException or PublishException)
    {
        if (lab && ex is BrokerUnreachableException)
        {
            app.Logger.LogError(ex, "BrokerUnreachableException");
            return Results.Problem("BrokerUnreachableException", statusCode: 500);
        }
        return Results.Problem("Chua xac nhan duoc viec gui den RabbitMQ.", statusCode: 503);
    }
    statuses[id] = "Processing";
    string url = $"/api/submissions/{id}";
    return Results.Accepted(url, new SubmissionAcceptedResponse(id, statuses[id], url));
});
app.MapGet("/api/submissions/{id:int}", (int id) => statuses.TryGetValue(id, out var status)
    ? Results.Ok(new SubmissionStatusResponse(id, status)) : Results.NotFound());
app.Run();
