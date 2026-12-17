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
    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.Problem(
            title: "Du lieu khong hop le",
            detail: "Thieu truong studentId.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    if (request.AnswerText is null)
    {
        return Results.Problem(
            title: "Du lieu khong hop le",
            detail: "Thieu truong answerText.",
            statusCode: StatusCodes.Status400BadRequest);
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
                AnswerText = submission.AnswerText ?? ""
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
            statusCode: StatusCodes.Status503ServiceUnavailable);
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
        return Results.Problem(
            title: "Du lieu khong hop le",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: StatusCodes.Status400BadRequest);
    }
    catch (RpcException ex)
    {
        return Results.Problem(
            title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

// BT3: Diem cuoi REST cung logic cham bai de so sanh 100 lan voi gRPC
app.MapPost("/api/grading", (RestGradingRequest request) =>
{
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

    if (!string.Equals(request.StudentId, "BENCH", StringComparison.Ordinal))
    {
        Console.WriteLine($"[REST-Grading] cham bai {request.SubmissionId} cua {request.StudentId}: {score} diem");
    }

    return Results.Ok(new SubmissionResult(
        request.SubmissionId,
        score,
        feedback,
        "Submission.GrpcApi.Rest"));
});

app.Run();

public sealed record SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText);

public sealed record RestGradingRequest(int SubmissionId, int AssignmentId, string? StudentId, string? AnswerText);

public sealed record StoredSubmission(int SubmissionId, int AssignmentId, string StudentId, string AnswerText);

public sealed record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);
