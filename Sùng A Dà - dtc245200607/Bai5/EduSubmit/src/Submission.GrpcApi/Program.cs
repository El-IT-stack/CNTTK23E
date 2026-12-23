using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);
var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(sp => new GradingService.GradingServiceClient(sp.GetRequiredService<GrpcChannel>()));
builder.Services.AddSingleton(sp => new NotificationService.NotificationServiceClient(sp.GetRequiredService<GrpcChannel>()));
builder.Services.AddSingleton<SubmissionIdGenerator>();

var app = builder.Build();

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    NotificationService.NotificationServiceClient notificationClient,
    SubmissionIdGenerator ids,
    CancellationToken cancellationToken) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText))
        return Results.BadRequest(new { error = "assignmentId, studentId va answerText la bat buoc." });

    var submissionId = ids.Next();
    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(new GradeSubmissionRequest
        {
            SubmissionId = submissionId,
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId.Trim(),
            AnswerText = request.AnswerText
        }, deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: cancellationToken);

        try
        {
            await notificationClient.SendNotificationAsync(new SendNotificationRequest
            {
                StudentId = request.StudentId.Trim(),
                Kind = NotificationKind.Graded,
                Message = $"Bai nop {submissionId} da duoc cham: {reply.Score} diem."
            }, deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: cancellationToken);
        }
        catch (RpcException)
        {
            // A notification outage should not discard a grade that was already saved.
        }

        return Results.Ok(new SubmissionResult(reply.SubmissionId, reply.Score, reply.Feedback, reply.Grader));
    }
    catch (RpcException ex)
    {
        return Results.Problem(
            title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapGet("/api/submissions/history/{studentId}", async (
    string studentId,
    GradingService.GradingServiceClient gradingClient,
    CancellationToken cancellationToken) =>
{
    try
    {
        var history = await gradingClient.GetSubmissionHistoryAsync(
            new HistoryRequest { StudentId = studentId },
            deadline: DateTime.UtcNow.AddSeconds(3),
            cancellationToken: cancellationToken);
        return Results.Ok(history);
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
    {
        return Results.BadRequest(new { error = ex.Status.Detail });
    }
    catch (RpcException ex)
    {
        return Results.Problem(title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapGet("/", () => "EduSubmit JSON API is running. POST /api/submissions to submit work.");
app.Run();

public sealed record SubmitAssignmentRequest(int AssignmentId, string StudentId, string AnswerText);
public sealed record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);

public sealed class SubmissionIdGenerator
{
    private int _current = 1000;
    public int Next() => Interlocked.Increment(ref _current);
}
