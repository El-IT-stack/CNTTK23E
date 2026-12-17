using EduSubmit.Grpc;
using Grpc.Net.Client;
using Grpc.Core;

var builder = WebApplication.CreateBuilder(args);

var gradingUrl = builder.Configuration["GradingUrl"]
    ?? "http://localhost:5101";

builder.Services.AddSingleton(_ =>
    GrpcChannel.ForAddress(gradingUrl));

builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(
        provider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();

var lastSubmissionId = 1000;

app.MapGet("/", () =>
    $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.BadRequest(new { error = "Thieu studentId." });
    }

    var submission = new StoredSubmission(
        Interlocked.Increment(ref lastSubmissionId),
        request.AssignmentId,
        request.StudentId,
        request.AnswerText ?? "");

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
            cancellationToken: cancellationToken);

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

app.Run();

public record SubmitAssignmentRequest(
    int AssignmentId,
    string StudentId,
    string? AnswerText);

public record StoredSubmission(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    string AnswerText);

public record SubmissionResult(
    int SubmissionId,
    int Score,
    string Feedback,
    string Grader);
