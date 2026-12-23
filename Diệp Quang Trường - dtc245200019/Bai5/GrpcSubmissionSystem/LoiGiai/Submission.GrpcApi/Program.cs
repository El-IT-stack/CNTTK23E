using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);
var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(provider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();
int nextSubmissionId = 1000;

app.MapGet("/", () => Results.Text(
    $"Submission.GrpcApi (LoiGiai) dang chay. /api/submissions -> gRPC {gradingUrl} | /api/grading -> REST benchmark (:5102)",
    "text/plain"));

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    HttpContext httpContext) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId))
        return Results.BadRequest(new { error = "Thieu studentId." });

    if (string.IsNullOrWhiteSpace(request.AnswerText))
        return Results.BadRequest(new { error = "Thieu answerText hoac answerText rong." });

    var submissionId = Interlocked.Increment(ref nextSubmissionId);

    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(
            new GradeSubmissionRequest
            {
                SubmissionId = submissionId,
                AssignmentId = request.AssignmentId,
                StudentId = request.StudentId.Trim(),
                AnswerText = request.AnswerText
            },
            deadline: DateTime.UtcNow.AddSeconds(3),
            cancellationToken: httpContext.RequestAborted);

        return Results.Ok(new SubmissionResult(
            submissionId,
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
    catch (RpcException ex)
    {
        return Results.Problem(
            title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: 503);
    }
});

// BT3 (Slide 61): API REST chay cung logic cham bai de benchmark REST vs gRPC (100 luot studentId="BENCH")
app.MapPost("/api/grading", (RestGradeRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId))
        return Results.BadRequest(new { error = "Thieu studentId." });

    if (string.IsNullOrWhiteSpace(request.AnswerText))
        return Results.BadRequest(new { error = "Thieu answerText hoac answerText rong." });

    var normalizedAnswer = request.AnswerText.Trim();
    var score = normalizedAnswer.Length switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _     => 3
    };

    var feedback = score >= 8
        ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
        : "Bai nop can bo sung lap luan va vi du cu the hon.";

    if (!string.Equals(request.StudentId, "BENCH", StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine($"[REST Grading] cham bai {request.SubmissionId} cua {request.StudentId}: {score} diem");
    }

    return Results.Ok(new
    {
        submissionId = request.SubmissionId,
        score,
        feedback,
        grader = "REST /api/grading"
    });
});

app.Run();

public record SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText);
public record RestGradeRequest(int SubmissionId, int AssignmentId, string? StudentId, string? AnswerText);
public record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);
