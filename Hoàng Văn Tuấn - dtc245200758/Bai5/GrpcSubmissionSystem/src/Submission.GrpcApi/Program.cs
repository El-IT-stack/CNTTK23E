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
var nextSubmissionId = 1001;

app.MapGet("/", () => "Submission.GrpcApi dang chay. POST /api/submissions -> gRPC " + gradingUrl);

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    CancellationToken cancellationToken) =>
{
    if (request.AssignmentId <= 0)
    {
        return Results.Problem(
            title: "Du lieu bai nop khong hop le",
            detail: "assignmentId phai lon hon 0.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.Problem(
            title: "Du lieu bai nop khong hop le",
            detail: "studentId khong duoc de trong.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    var submissionId = Interlocked.Increment(ref nextSubmissionId) - 1;
    var submission = new StoredSubmission(
        submissionId,
        request.AssignmentId,
        request.StudentId,
        request.AnswerText ?? string.Empty);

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
            statusCode: MapGrpcStatus(ex.StatusCode));
    }
});

app.MapGet("/api/submissions/history/{studentId}", async (
    string studentId,
    GradingService.GradingServiceClient gradingClient,
    CancellationToken cancellationToken) =>
{
    try
    {
        var reply = await gradingClient.GetSubmissionHistoryAsync(
            new HistoryRequest { StudentId = studentId },
            deadline: DateTime.UtcNow.AddSeconds(3),
            cancellationToken: cancellationToken);

        return Results.Ok(new
        {
            studentId = reply.StudentId,
            records = reply.Records.Select(record => new
            {
                submissionId = record.SubmissionId,
                assignmentId = record.AssignmentId,
                studentId = record.StudentId,
                score = record.Score,
                feedback = record.Feedback,
                gradedAt = record.GradedAt
            })
        });
    }
    catch (RpcException ex)
    {
        return Results.Problem(
            title: "Khong lay duoc lich su bai nop",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: MapGrpcStatus(ex.StatusCode));
    }
});

app.Run();

static int MapGrpcStatus(StatusCode statusCode) => statusCode switch
{
    StatusCode.InvalidArgument => StatusCodes.Status400BadRequest,
    StatusCode.Unavailable or StatusCode.DeadlineExceeded =>
        StatusCodes.Status503ServiceUnavailable,
    _ => StatusCodes.Status502BadGateway
};

/// <summary>Payload nộp bài.</summary>
public sealed record SubmitAssignmentRequest(
    int AssignmentId,
    string? StudentId,
    string? AnswerText);

/// <summary>Bài nộp đã lưu tạm trong API.</summary>
public sealed record StoredSubmission(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    string AnswerText);

/// <summary>Kết quả chấm bài trả cho máy khách REST.</summary>
public sealed record SubmissionResult(
    int SubmissionId,
    int Score,
    string Feedback,
    string Grader);
