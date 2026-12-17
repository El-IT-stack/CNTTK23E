using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);

var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

// Buoc 4: Dang ky 1 GrpcChannel dung chung (Singleton) va GradingServiceClient vao DI
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(
        provider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();

var nextSubmissionId = 1000;

// Diem kiem tra API cong 5000 (Slide 55)
app.MapGet("/", () =>
    $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");

// Buoc 5: REST bien ngoai nhan JSON -> doi sang Protobuf -> goi gRPC -> tra JSON
app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    HttpContext httpContext) =>
{
    // Sua loi thieu answerText / studentId cua code giao trinh (Slide 59):
    // Chuoi Protobuf khong nhan null (se nem ArgumentNullException 500), nen kiem tra va tra 400 Bad Request
    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.BadRequest(new { error = "Thieu studentId." });
    }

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

// REST tien ich goi BT1 GetSubmissionHistory qua gRPC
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
            submissionId = r.SubmissionId,
            assignmentId = r.AssignmentId,
            studentId = r.StudentId,
            score = r.Score,
            feedback = r.Feedback,
            gradedAt = r.GradedAt
        });

        return Results.Ok(new
        {
            studentId = reply.StudentId,
            count = reply.Records.Count,
            records = items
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

// BT3: Diem cuoi REST cham diem truc tiep cung logic (de so sanh 100 lan REST vs gRPC cong bang)
app.MapPost("/api/grading", (RestGradingRequest request) =>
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
        "Submission.GrpcApi(REST)"));
});

app.Run();

record SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText);
record StoredSubmission(int SubmissionId, int AssignmentId, string StudentId, string AnswerText);
record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);
record RestGradingRequest(int SubmissionId, int AssignmentId, string StudentId, string? AnswerText);
