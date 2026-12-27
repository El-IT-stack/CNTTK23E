using System.Text.Json;
using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);

var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(sp =>
    new GradingService.GradingServiceClient(sp.GetRequiredService<GrpcChannel>()));

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.GrpcApi",
    status = "running",
    gradingUrl
}));

app.MapPost("/api/submissions", async (
    HttpContext httpContext,
    GradingService.GradingServiceClient gradingClient) =>
{
    if (!httpContext.Request.HasJsonContentType())
    {
        return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    }

    CreateSubmissionRequest? input;
    try
    {
        input = await httpContext.Request.ReadFromJsonAsync<CreateSubmissionRequest>();
    }
    catch (JsonException)
    {
        return Results.BadRequest(new
        {
            code = "INVALID_JSON",
            message = "Du lieu JSON khong hop le."
        });
    }

    if (input is null)
    {
        return Results.BadRequest(new
        {
            code = "INVALID_JSON",
            message = "Request body khong duoc rong."
        });
    }

    if (string.IsNullOrWhiteSpace(input.AnswerText))
    {
        return Results.BadRequest(new
        {
            code = "INVALID_SUBMISSION",
            message = "answerText khong duoc de trong."
        });
    }

    var studentId = string.IsNullOrWhiteSpace(input.StudentId) ? "SV001" : input.StudentId.Trim();
    var assignmentId = input.AssignmentId > 0 ? input.AssignmentId : 1;
    var submissionId = input.SubmissionId > 0 ? input.SubmissionId : 1001;

    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(new GradeSubmissionRequest
        {
            SubmissionId = submissionId,
            AssignmentId = assignmentId,
            StudentId = studentId,
            AnswerText = input.AnswerText
        });

        return Results.Ok(new
        {
            submissionId = reply.SubmissionId,
            assignmentId,
            studentId,
            score = reply.Score,
            feedback = reply.Feedback,
            grader = reply.Grader
        });
    }
    catch (RpcException ex)
    {
        return Results.Json(new
        {
            code = "GRADING_SERVICE_UNAVAILABLE",
            rpcStatus = ex.StatusCode.ToString(),
            message = ex.Status.Detail
        }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapGet("/api/submissions/history", async (
    string? studentId,
    GradingService.GradingServiceClient gradingClient) =>
{
    try
    {
        var history = await gradingClient.GetSubmissionHistoryAsync(
            new SubmissionHistoryRequest { StudentId = studentId ?? string.Empty });

        return Results.Ok(history.Items.Select(item => new
        {
            submissionId = item.SubmissionId,
            assignmentId = item.AssignmentId,
            studentId = item.StudentId,
            score = item.Score,
            feedback = item.Feedback,
            grader = item.Grader,
            gradedAt = item.GradedAt
        }));
    }
    catch (RpcException ex)
    {
        return Results.Json(new
        {
            code = "GRADING_SERVICE_UNAVAILABLE",
            rpcStatus = ex.StatusCode.ToString(),
            message = ex.Status.Detail
        }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();

record CreateSubmissionRequest(
    int SubmissionId,
    int AssignmentId,
    string? StudentId,
    string? AnswerText);
