using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);
var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(provider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();
var nextSubmissionId = 1000;

app.MapGet("/", () => $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    CancellationToken requestAborted) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId))
        return Results.BadRequest(new { error = "Thieu studentId." });

    var submission = new StoredSubmission(Interlocked.Increment(ref nextSubmissionId),
        request.AssignmentId, request.StudentId, request.AnswerText ?? "");

    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(new GradeSubmissionRequest
        {
            SubmissionId = submission.SubmissionId,
            AssignmentId = submission.AssignmentId,
            StudentId = submission.StudentId,
            AnswerText = submission.AnswerText
        }, deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: requestAborted);

        return Results.Ok(new SubmissionResult(reply.SubmissionId, reply.Score, reply.Feedback, reply.Grader));
    }
    catch (RpcException ex) when (!requestAborted.IsCancellationRequested)
    {
        return Results.Problem(title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}", statusCode: 503);
    }
    catch (RpcException) when (requestAborted.IsCancellationRequested)
    {
        requestAborted.ThrowIfCancellationRequested();
        throw;
    }
});

app.Run();

record SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText);
record StoredSubmission(int SubmissionId, int AssignmentId, string StudentId, string AnswerText);
record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);
