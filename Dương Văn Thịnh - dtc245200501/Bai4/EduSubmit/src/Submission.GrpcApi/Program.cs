using System.Threading;
using EduSubmit.Grpc;
using Submission.GrpcApi.Models;
using Submission.GrpcApi.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddGrpc();
builder.Services.AddSingleton<NotificationHub>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";
builder.Services.AddSingleton(_ => Grpc.Net.Client.GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider => new GradingService.GradingServiceClient(
    provider.GetRequiredService<Grpc.Net.Client.GrpcChannel>()));

var app = builder.Build();
app.MapGrpcService<NotificationService>();
app.MapGet("/", () => "EduSubmit submission API is running. REST: port 5000; gRPC notifications: port 5002.");
app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    RabbitMqPublisher events,
    NotificationHub notificationHub,
    ILogger<Program> logger,
    HttpContext http) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new { error = "assignmentId, studentId and answerText are required; assignmentId must be positive." });
    }

    var submissionId = Interlocked.Increment(ref SubmissionIdSequence.Value);
    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(new GradeSubmissionRequest
        {
            SubmissionId = submissionId,
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId.Trim(),
            AnswerText = request.AnswerText.Trim()
        }, deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: http.RequestAborted);

        var gradedAt = DateTimeOffset.UtcNow.ToString("O");
        var gradedEvent = new GradedSubmissionEvent(
            reply.SubmissionId,
            request.AssignmentId,
            request.StudentId.Trim(),
            reply.Score,
            reply.Feedback,
            gradedAt);

        try
        {
            await events.PublishAsync(gradedEvent, http.RequestAborted);
        }
        catch (RabbitMqPublishException exception)
        {
            logger.LogWarning(exception, "RabbitMQ is unavailable; publishing the grading notification in this API process.");
            notificationHub.Publish(new EduSubmit.Notifications.Notification
            {
                StudentId = request.StudentId.Trim(),
                Kind = EduSubmit.Notifications.NotificationKind.Graded,
                Message = $"Submission {reply.SubmissionId} received score {reply.Score}/10. {reply.Feedback}",
                CreatedAt = gradedAt
            });
        }

        return Results.Ok(new SubmissionResult(reply.SubmissionId, reply.Score, reply.Feedback, reply.Grader));
    }
    catch (Grpc.Core.RpcException exception)
    {
        return Results.Problem(
            title: "Grading service did not respond",
            detail: $"gRPC {exception.StatusCode}: {exception.Status.Detail}",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();

static class SubmissionIdSequence
{
    public static int Value = 1000;
}
