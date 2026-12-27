using System.Collections.Concurrent;
using System.Diagnostics;
using EduSubmit.Contracts;
using RabbitMQ.Client.Exceptions;
using Submission.Api;

var builder = WebApplication.CreateBuilder(args);

// Đảm bảo vẫn đọc được appsettings khi chạy DLL từ thư mục bất kỳ
builder.Configuration
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true, reloadOnChange: true)
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, $"appsettings.{builder.Environment.EnvironmentName}.json"), optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

// Lưu trạng thái bài nộp trong bộ nhớ để tra cứu qua GET /api/submissions/{id}
var submissions = new ConcurrentDictionary<Guid, SubmissionRecord>();

// GET / : Kiểm tra API đang chạy
app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit.Submission.Api",
    status = "running",
    queue = MessagingNames.GradingJobsQueue
}));

// 1. POST /api/submissions : Nộp bài bất đồng bộ qua RabbitMQ -> trả 202 Accepted ngay
app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    RabbitMqPublisher publisher,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    // Kiểm tra StudentId, AssignmentId và Priority (1..3 theo BT1)
    // Lưu ý PT1: Không chặn AnswerText rỗng ở API để minh họa lỗi ở Worker (API vẫn trả 202, Worker lỗi và giữ Unacked = 1)
    var validationError = ValidateRequest(request, requireAnswerText: false);
    if (validationError is not null)
    {
        return Results.BadRequest(new { error = "VALIDATION_ERROR", message = validationError });
    }

    var submissionId = Guid.NewGuid();
    var submittedAt = DateTimeOffset.UtcNow;

    var job = new GradingJobMessage(
        SubmissionId: submissionId,
        StudentId: request.StudentId.Trim(),
        AssignmentId: request.AssignmentId.Trim(),
        AnswerText: request.AnswerText?.Trim() ?? string.Empty,
        SubmittedAt: submittedAt,
        Priority: request.Priority);

    var record = new SubmissionRecord(
        SubmissionId: submissionId,
        StudentId: job.StudentId,
        AssignmentId: job.AssignmentId,
        AnswerText: job.AnswerText,
        Priority: job.Priority,
        Status: SubmissionStatus.Processing,
        SubmittedAt: submittedAt);

    try
    {
        await publisher.PublishGradingJobAsync(job, ct);
    }
    catch (Exception ex) when (ex is BrokerUnreachableException or AlreadyClosedException or IOException or OperationCanceledException)
    {
        logger.LogError(ex, "PT2 - Khong the ket noi toi RabbitMQ Broker khi gui bai nop {SubmissionId}.", submissionId);
        // PT2: Trả HTTP 500 kèm tên ngoại lệ BrokerUnreachableException đúng theo yêu cầu phá thử
        return Results.Json(new
        {
            error = ex.GetType().Name,
            title = "RabbitMQ Broker unreachable",
            status = 500,
            detail = ex.Message
        }, statusCode: StatusCodes.Status500InternalServerError);
    }

    submissions[submissionId] = record;

    var statusUrl = $"/api/submissions/{submissionId}";
    var response = new SubmissionAcceptedResponse(
        SubmissionId: submissionId,
        Status: SubmissionStatus.Processing,
        Priority: job.Priority,
        StatusUrl: statusUrl,
        SubmittedAt: submittedAt);

    // Trả HTTP 202 Accepted ngay lập tức, không chờ Worker chấm bài
    return Results.Accepted(statusUrl, response);
});

// 2. GET /api/submissions/{id} : Tra cứu trạng thái bài nộp
app.MapGet("/api/submissions/{id:guid}", (Guid id) =>
{
    if (!submissions.TryGetValue(id, out var record))
    {
        return Results.NotFound(new
        {
            error = "SUBMISSION_NOT_FOUND",
            message = $"Khong tim thay bai nop voi SubmissionId = {id}"
        });
    }

    return Results.Ok(record);
});

// Endpoint nội bộ để Worker cập nhật kết quả chấm bài (nếu API đang chạy)
app.MapPost("/api/submissions/{id:guid}/result", (Guid id, GradingResult result) =>
{
    if (!submissions.TryGetValue(id, out var existing))
    {
        return Results.NotFound();
    }

    var updated = existing with
    {
        Status = SubmissionStatus.Graded,
        Score = result.Score,
        Feedback = result.Feedback,
        GradedBy = result.GradedBy,
        GradedAt = result.GradedAt
    };

    submissions[id] = updated;
    return Results.Ok(updated);
});

// 3. POST /api/submissions/sync-demo : Mô phỏng xử lý đồng bộ (chờ ~2 giây) để so sánh với bất đồng bộ
app.MapPost("/api/submissions/sync-demo", async (SubmitAssignmentRequest request, CancellationToken ct) =>
{
    var validationError = ValidateRequest(request, requireAnswerText: true);
    if (validationError is not null)
    {
        return Results.BadRequest(new { error = "VALIDATION_ERROR", message = validationError });
    }

    var sw = Stopwatch.StartNew();
    await Task.Delay(TimeSpan.FromSeconds(2), ct); // Giả lập chấm bài đồng bộ ngay trong request HTTP
    sw.Stop();

    var submissionId = Guid.NewGuid();
    var answer = request.AnswerText!.Trim();
    var score = Math.Min(10.0, Math.Round(5.0 + answer.Length / 10.0, 1));

    return Results.Ok(new
    {
        mode = "synchronous",
        submissionId,
        studentId = request.StudentId.Trim(),
        assignmentId = request.AssignmentId.Trim(),
        priority = request.Priority,
        status = SubmissionStatus.Graded.ToString(),
        score,
        elapsedMs = sw.ElapsedMilliseconds,
        note = "API bi chan ~2 giay de cho cham xong moi tra 200 OK."
    });
});

app.Run();

static string? ValidateRequest(SubmitAssignmentRequest request, bool requireAnswerText)
{
    if (string.IsNullOrWhiteSpace(request.StudentId))
        return "StudentId khong duoc de trong.";

    if (string.IsNullOrWhiteSpace(request.AssignmentId))
        return "AssignmentId khong duoc de trong.";

    if (requireAnswerText && string.IsNullOrWhiteSpace(request.AnswerText))
        return "AnswerText khong duoc de trong.";

    // BT1: Priority chỉ chấp nhận giá trị từ 1 đến 3
    if (request.Priority is < 1 or > 3)
        return $"Priority phai nam trong khoang tu 1 den 3 (gia tri nhan duoc: {request.Priority}).";

    return null;
}
