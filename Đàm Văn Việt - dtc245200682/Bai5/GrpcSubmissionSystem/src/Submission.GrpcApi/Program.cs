using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);
var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider => new GradingService.GradingServiceClient(
    provider.GetRequiredService<GrpcChannel>()));
builder.Services.AddSingleton<SubmissionIds>();
var app = builder.Build();
app.MapGet("/", () => $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request,
    GradingService.GradingServiceClient grading, SubmissionIds ids, CancellationToken cancellationToken) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId) ||
        string.IsNullOrWhiteSpace(request.AnswerText))
        return Results.BadRequest(new
        {
            code = "INVALID_SUBMISSION",
            message = "Can assignmentId duong, studentId va answerText khong rong."
        });

    try
    {
        var reply = await grading.GradeSubmissionAsync(new GradeSubmissionRequest
        {
            SubmissionId = ids.Next(),
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId.Trim(),
            AnswerText = request.AnswerText
        }, deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: cancellationToken);
        return Results.Ok(new { reply.SubmissionId, reply.Score, reply.Feedback, reply.Grader });
    }
    catch (RpcException ex)
    {
        return Results.Problem(title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: ex.StatusCode == StatusCode.InvalidArgument ? 400 :
                ex.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested ? 499 : 503);
    }
});
app.MapGet("/api/submissions/history/{studentId}", async (string studentId,
    GradingService.GradingServiceClient grading, CancellationToken cancellationToken) =>
{
    try
    {
        var reply = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = studentId },
            deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: cancellationToken);
        return Results.Ok(new
        {
            reply.StudentId,
            records = reply.Records.Select(r => new
            {
                r.SubmissionId, r.AssignmentId, r.StudentId, r.Score, r.Feedback, r.GradedAt
            })
        });
    }
    catch (RpcException ex)
    {
        return Results.Problem(title: "Khong doc duoc lich su cham bai",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: ex.StatusCode == StatusCode.InvalidArgument ? 400 :
                ex.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested ? 499 : 503);
    }
});
app.Run();

record SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText);
sealed class SubmissionIds
{
    private int value = 1000;
    public int Next() => Interlocked.Increment(ref value);
}
