using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);
var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider => new GradingService.GradingServiceClient(
    provider.GetRequiredService<GrpcChannel>()));
var app = builder.Build();
var lastSubmissionId = 1000;
app.MapGet("/", () => $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient, CancellationToken cancellationToken) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId)
        || request.AnswerText is null)
        return Results.BadRequest(new { code = "INVALID_SUBMISSION", message = "Can assignmentId duong, studentId va answerText." });

    var submissionId = Interlocked.Increment(ref lastSubmissionId);
    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(new GradeSubmissionRequest
        {
            SubmissionId = submissionId, AssignmentId = request.AssignmentId,
            StudentId = request.StudentId.Trim(), AnswerText = request.AnswerText
        }, deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: cancellationToken);
        return Results.Ok(new SubmissionResult(reply.SubmissionId, reply.Score, reply.Feedback, reply.Grader));
    }
    catch (RpcException exception)
    {
        return Results.Problem(title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {exception.StatusCode}: {exception.Status.Detail}", statusCode: 503);
    }
});
app.Run();

record SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText);
record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);
