using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);

var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

// Đăng ký 1 GrpcChannel dùng chung (Singleton) và GradingServiceClient vào DI
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(provider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();

var nextSubmissionId = 1000;

app.MapGet("/", () =>
    $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");

// Cửa trước REST nhận JSON, chuyển sang Protobuf gọi dịch vụ chấm gRPC nội bộ
app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    HttpContext httpContext) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.BadRequest(new { error = "Thieu studentId." });
    }

    // Khắc phục lỗi giáo trình (Slide 59): chuỗi Protobuf không nhận null -> trả 400 thay vì 500 ArgumentNullException
    if (request.AnswerText is null)
    {
        return Results.BadRequest(new { error = "Thieu answerText (chuoi Protobuf khong nhan null)." });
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

// Điểm cuối REST gọi gRPC BT1 GetSubmissionHistory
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

        var items = reply.Records.Select(r => new
        {
            r.SubmissionId,
            r.AssignmentId,
            r.StudentId,
            r.Score,
            r.Feedback,
            r.GradedAt
        });

        return Results.Ok(new { studentId = reply.StudentId, records = items });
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

// BT3: Điểm cuối REST có cùng logic chấm điểm để đo so sánh 100 lần gọi REST vs gRPC
app.MapPost("/api/grading", (RestGradeRequest request) =>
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

record SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText);
record RestGradeRequest(int SubmissionId, int AssignmentId, string? StudentId, string? AnswerText);
record StoredSubmission(int SubmissionId, int AssignmentId, string StudentId, string AnswerText);
record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);
