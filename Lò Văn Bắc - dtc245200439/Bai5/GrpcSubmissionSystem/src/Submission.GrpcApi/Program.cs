using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);

var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(provider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();

var nextSubmissionId = 1000;

app.MapGet("/", () => $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    HttpContext httpContext) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.BadRequest(new
        {
            error = "assignmentId phai > 0 va studentId khong duoc de trong."
        });
    }

    if (request.AnswerText is null)
    {
        return Results.BadRequest(new
        {
            error = "Thieu truong answerText."
        });
    }

    var submissionId = Interlocked.Increment(ref nextSubmissionId);
    var submission = new StoredSubmission(
        submissionId,
        request.AssignmentId,
        request.StudentId.Trim(),
        request.AnswerText);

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

app.MapGet("/api/submissions/history/{studentId}", async (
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
                submissionId = r.SubmissionId,
                assignmentId = r.AssignmentId,
                studentId = r.StudentId,
                score = r.Score,
                feedback = r.Feedback,
                gradedAt = r.GradedAt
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

// BT3: REST endpoint cung logic cham bai de so sanh kich thuoc va thoi gian voi gRPC
app.MapPost("/api/grading", (GradeDirectRequest request) =>
{
    var normalizedAnswer = (request.AnswerText ?? string.Empty).Trim();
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

    return Results.Ok(new SubmissionResult(
        request.SubmissionId,
        score,
        feedback,
        "Submission.GrpcApi.Rest"));
});

app.Run();

public sealed record SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText);
public sealed record StoredSubmission(int SubmissionId, int AssignmentId, string StudentId, string AnswerText);
public sealed record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);
public sealed record GradeDirectRequest(int SubmissionId, int AssignmentId, string StudentId, string? AnswerText);
