using System.Threading;
using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);

// Bước 4: Đọc GradingUrl và đăng ký GrpcChannel + GradingServiceClient vào DI
var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(provider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();

// Tuyến kiểm tra hoạt động cổng REST
app.MapGet("/", () =>
    $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");

// Bộ đếm mã bài nộp tự tăng bắt đầu từ 1001 (phục vụ lưu lịch sử BT1)
var nextSubmissionId = 1000;

// Bước 5: Nhận JSON -> gọi gRPC GradeSubmission -> trả JSON
app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    CancellationToken cancellationToken) =>
{
    var submissionId = Interlocked.Increment(ref nextSubmissionId);

    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(
            new GradeSubmissionRequest
            {
                SubmissionId = submissionId,
                AssignmentId = request.AssignmentId,
                StudentId = request.StudentId ?? string.Empty,
                AnswerText = request.AnswerText ?? string.Empty
            },
            deadline: DateTime.UtcNow.AddSeconds(3),
            cancellationToken: cancellationToken);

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

app.Run();

// Các record DTO cho giao tiếp REST/JSON
public record SubmitAssignmentRequest(int AssignmentId, string? StudentId, string? AnswerText);
public record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);