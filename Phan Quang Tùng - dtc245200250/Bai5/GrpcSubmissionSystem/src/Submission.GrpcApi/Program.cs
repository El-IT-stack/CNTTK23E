using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);

var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

// Dang ky GrpcChannel dung chung (giu ket noi HTTP/2) va GradingServiceClient vao DI
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(provider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();
var nextSubmissionId = 1000;

app.MapGet("/", () =>
    $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");

// Bien ngoai nhan REST/JSON -> chuyen sang Protobuf goi gRPC -> tra ket qua JSON
app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    HttpContext httpContext) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.BadRequest(new
        {
            error = "Du lieu khong hop le: assignmentId phai > 0 va studentId khong duoc rong."
        });
    }

    var id = request.SubmissionId is > 0
        ? request.SubmissionId.Value
        : Interlocked.Increment(ref nextSubmissionId);

    // Sua loi code giao trinh (Slide 59): Protobuf string khong nhan null -> request.AnswerText ?? ""
    var answerText = request.AnswerText ?? "";
    var submission = new StoredSubmission(id, request.AssignmentId, request.StudentId.Trim(), answerText);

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
            reply.SubmissionId,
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

// Tra cuu lich su cham bai qua REST (goi BT1 GetSubmissionHistory cua gRPC)
app.MapGet("/api/submissions/history/{studentId}", async (
    string studentId,
    GradingService.GradingServiceClient gradingClient,
    HttpContext httpContext) =>
{
    try
    {
        var history = await gradingClient.GetSubmissionHistoryAsync(
            new HistoryRequest { StudentId = studentId },
            deadline: DateTime.UtcNow.AddSeconds(3),
            cancellationToken: httpContext.RequestAborted);

        return Results.Ok(new
        {
            studentId = history.StudentId,
            count = history.Records.Count,
            records = history.Records.Select(r => new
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

// BT3: Diem cuoi REST POST /api/grading cung logic cham de so sanh cong bang 100 lan REST vs gRPC
app.MapPost("/api/grading", (DirectGradeRequest req) =>
{
    var normalized = (req.AnswerText ?? "").Trim();
    var score = normalized.Length switch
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
        req.SubmissionId,
        score,
        feedback,
        "REST.GradingEndpoint"));
});

app.Run();

record SubmitAssignmentRequest(
    int AssignmentId,
    string? StudentId,
    string? AnswerText,
    int? SubmissionId = null);

record DirectGradeRequest(
    int SubmissionId,
    int AssignmentId,
    string? StudentId,
    string? AnswerText);

record StoredSubmission(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    string AnswerText);

record SubmissionResult(
    int SubmissionId,
    int Score,
    string Feedback,
    string Grader);
