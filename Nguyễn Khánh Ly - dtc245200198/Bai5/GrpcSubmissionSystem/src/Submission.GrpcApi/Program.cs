using System.Text.Json;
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

var nextSubmissionId = 1000;

app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.GrpcApi",
    status = "running",
    gradingUrl,
    usage = "POST /api/submissions voi JSON { assignmentId, studentId, answerText }"
}));

app.MapPost("/api/submissions", async (
    HttpRequest httpRequest,
    GradingService.GradingServiceClient gradingClient,
    CancellationToken cancellationToken) =>
{
    SubmitAssignmentRequest? request;
    try
    {
        request = await httpRequest.ReadFromJsonAsync<SubmitAssignmentRequest>(cancellationToken);
    }
    catch (JsonException)
    {
        return Results.Problem(
            title: "Du lieu JSON khong hop le",
            detail: "Vui long kiem tra lai cu phap JSON.",
            statusCode: StatusCodes.Status400BadRequest);
    }
    catch (BadHttpRequestException)
    {
        return Results.Problem(
            title: "Yeu cau HTTP khong hop le",
            detail: "Khong doc duoc noi dung JSON tu request body.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    if (request is null)
    {
        return Results.Problem(
            title: "Thieu du lieu bai nop",
            detail: "Body JSON khong duoc rong.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    if (request.AssignmentId <= 0)
    {
        return Results.Problem(
            title: "Du lieu khong hop le",
            detail: "assignmentId phai lon hon 0.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.Problem(
            title: "Thieu thong tin bat buoc",
            detail: "studentId khong duoc de trong.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    if (request.AnswerText is null)
    {
        return Results.Problem(
            title: "Thieu thong tin bat buoc",
            detail: "answerText la truong bat buoc.",
            statusCode: StatusCodes.Status400BadRequest);
    }

    var submissionId = Interlocked.Increment(ref nextSubmissionId);

    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(
            new GradeSubmissionRequest
            {
                SubmissionId = submissionId,
                AssignmentId = request.AssignmentId,
                StudentId = request.StudentId.Trim(),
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
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();

public sealed record SubmitAssignmentRequest(
    int AssignmentId,
    string? StudentId,
    string? AnswerText);

public sealed record SubmissionResult(
    int SubmissionId,
    int Score,
    string Feedback,
    string Grader);
