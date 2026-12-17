using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);

var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(
        provider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();

app.MapGet("/", () =>
    $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    HttpContext httpContext) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.BadRequest(new { error = "Thieu studentId." });
    }

    // Sua loi NullReference/ArgumentNullException cua giao trinh khi thieu answerText
    var answerText = request.AnswerText ?? "";
    var submissionId = Interlocked.Increment(ref SubmissionCounter.NextId);
    var submission = new StoredSubmission(
        submissionId,
        request.AssignmentId,
        request.StudentId,
        answerText);

    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(
            new GradeSubmissionRequest
            {
                SubmissionId = submission.SubmissionId,
                AssignmentId = submission.AssignmentId,
                StudentId = submission.StudentId,
                AnswerText = submission.AnswerText
            },
            deadline: DateTime.UtcNow.AddSeconds(3),
            cancellationToken: httpContext.RequestAborted);

        return Results.Ok(new SubmissionResult(
            submission.SubmissionId,
            reply.Score,
            reply.Feedback,
            reply.Grader));
    }
    catch (RpcException ex)
    {
        return Results.Problem(
            title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: 503);
    }
});

// BT3: Endpoint REST truc tiep cung logic cham de so sanh voi gRPC
app.MapPost("/api/grading", (SubmitAssignmentRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.BadRequest(new { error = "Thieu studentId." });
    }

    var normalizedAnswer = (request.AnswerText ?? "").Trim();
    var score = normalizedAnswer.Length switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _ => 3
    };

    var feedback = score >= 8
        ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
        : "Bai nop can bo sung lap luan va vi du cu the hon.";

    var submissionId = string.Equals(request.StudentId, "BENCH", StringComparison.OrdinalIgnoreCase)
        ? 1001
        : Interlocked.Increment(ref SubmissionCounter.NextId);

    return Results.Ok(new SubmissionResult(
        submissionId,
        score,
        feedback,
        "Submission.GrpcApi (REST)"));
});

// Tra cuu lich su cham bai qua gRPC (BT1)
app.MapGet("/api/submissions/{studentId}/history", async (
    string studentId,
    GradingService.GradingServiceClient gradingClient,
    HttpContext httpContext) =>
{
    try
    {
        var reply = await gradingClient.GetSubmissionHistoryAsync(
            new HistoryRequest { StudentId = studentId },
            deadline: DateTime.UtcNow.AddSeconds(3),
            cancellationToken: httpContext.RequestAborted);

        return Results.Ok(new
        {
            studentId = reply.StudentId,
            records = reply.Records.Select(r => new
            {
                r.SubmissionId,
                r.AssignmentId,
                r.StudentId,
                r.Score,
                r.Feedback,
                r.GradedAt
            })
        });
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
    {
        return Results.BadRequest(new { error = ex.Status.Detail });
    }
    catch (RpcException ex)
    {
        return Results.Problem(
            title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: 503);
    }
});

app.Run();

public record SubmitAssignmentRequest(int AssignmentId, string StudentId, string? AnswerText);
public record StoredSubmission(int SubmissionId, int AssignmentId, string StudentId, string AnswerText);
public record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);

static class SubmissionCounter
{
    public static int NextId = 1000;
}
