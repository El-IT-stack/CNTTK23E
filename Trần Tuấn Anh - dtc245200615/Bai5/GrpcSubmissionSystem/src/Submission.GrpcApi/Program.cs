using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;
using Submission.GrpcApi.Contracts;
using Submission.GrpcApi.Services;

var builder = WebApplication.CreateBuilder(args);
var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(provider.GetRequiredService<GrpcChannel>()));
builder.Services.AddSingleton<SubmissionIdSequence>();

var app = builder.Build();

app.MapGet("/", () => "Submission.GrpcApi dang chay. POST /api/submissions -> gRPC " + gradingUrl);

app.MapPost("/api/submissions", async Task<IResult> (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient,
    SubmissionIdSequence ids,
    HttpContext httpContext) =>
{
    if (request.AssignmentId <= 0)
    {
        return Results.BadRequest(new { error = "assignmentId phai lon hon 0." });
    }

    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.BadRequest(new { error = "studentId khong duoc de trong." });
    }

    if (request.AnswerText is null)
    {
        return Results.BadRequest(new { error = "answerText la bat buoc." });
    }

    var submissionId = ids.Next();
    var studentId = request.StudentId.Trim();
    var answerText = request.AnswerText;

    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(
            new GradeSubmissionRequest
            {
                SubmissionId = submissionId,
                AssignmentId = request.AssignmentId,
                StudentId = studentId,
                AnswerText = answerText
            },
            deadline: DateTime.UtcNow.AddSeconds(3),
            cancellationToken: httpContext.RequestAborted);

        Console.WriteLine($"[Submission] da nhan diem bai {submissionId} cho {studentId}: {reply.Score}");
        return Results.Ok(new SubmissionResult(
            submissionId,
            reply.Score,
            reply.Feedback,
            reply.Grader));
    }
    catch (RpcException ex)
    {
        return Results.Problem(
            title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();
