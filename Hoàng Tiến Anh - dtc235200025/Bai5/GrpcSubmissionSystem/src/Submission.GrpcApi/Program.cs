using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);
var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(sp =>
    new GradingService.GradingServiceClient(sp.GetRequiredService<GrpcChannel>()));

var app = builder.Build();
var nextSubmissionId = 1000;
app.MapGet("/", () => $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request,
    GradingService.GradingServiceClient grading, CancellationToken cancellationToken) =>
{
    if (request.AnswerText is null)
        return Results.BadRequest(new { error = "Thieu answerText." });
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId))
        return Results.BadRequest(new { error = "Can assignmentId duong va studentId." });

    var submission = new GradeSubmissionRequest
    {
        SubmissionId = Interlocked.Increment(ref nextSubmissionId),
        AssignmentId = request.AssignmentId,
        StudentId = request.StudentId,
        AnswerText = request.AnswerText
    };

    try
    {
        using var call = grading.GradeSubmissionAsync(submission,
            deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: cancellationToken);
        var result = await call;
        return Results.Ok(new { result.SubmissionId, result.Score, result.Feedback, result.Grader });
    }
    catch (RpcException ex) when (!cancellationToken.IsCancellationRequested)
    {
        return Results.Problem(title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}", statusCode: 503);
    }
    catch (RpcException) when (cancellationToken.IsCancellationRequested)
    {
        return Results.StatusCode(499);
    }
});
app.Run();

record SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText);
