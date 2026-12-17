using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);

var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(sp =>
{
    var channel = sp.GetRequiredService<GrpcChannel>();
    return new GradingService.GradingServiceClient(channel);
});

var app = builder.Build();

app.MapGet("/", () => "Submission.GrpcApi dang chay.");

app.MapPost("/api/submissions", async (SubmissionRequest dto, GradingService.GradingServiceClient client) =>
{
    if (string.IsNullOrWhiteSpace(dto.AnswerText))
    {
        return Results.BadRequest(new { error = "answerText khong duoc de trong." });
    }

    var grpcRequest = new GradeSubmissionRequest
    {
        SubmissionId = dto.SubmissionId ?? 0,
        AssignmentId = dto.AssignmentId ?? string.Empty,
        StudentId = dto.StudentId ?? string.Empty,
        AnswerText = dto.AnswerText
    };

    try
    {
        var reply = await client.GradeSubmissionAsync(
            grpcRequest,
            deadline: DateTime.UtcNow.AddSeconds(3));

        return Results.Ok(new
        {
            reply.SubmissionId,
            reply.Score,
            reply.Feedback,
            reply.Grader
        });
    }
    catch (RpcException ex)
    {
        return Results.Json(
            new { error = "Dich vu cham bai khong kha dung.", status = ex.StatusCode.ToString(), detail = ex.Status.Detail },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapGet("/api/submissions/history/{studentId}", async (string studentId, GradingService.GradingServiceClient client) =>
{
    try
    {
        var reply = await client.GetSubmissionHistoryAsync(
            new HistoryRequest { StudentId = studentId },
            deadline: DateTime.UtcNow.AddSeconds(3));

        return Results.Ok(new
        {
            reply.StudentId,
            Records = reply.Records.Select(r => new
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
        return Results.Json(
            new { error = "Dich vu cham bai khong kha dung.", status = ex.StatusCode.ToString(), detail = ex.Status.Detail },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();

public record SubmissionRequest(int? SubmissionId, string? AssignmentId, string? StudentId, string? AnswerText);
