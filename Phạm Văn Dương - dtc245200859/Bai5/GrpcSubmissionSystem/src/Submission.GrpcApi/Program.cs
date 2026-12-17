using System.Text.Json;
using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

var builder = WebApplication.CreateBuilder(args);
var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(
        provider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();
var nextSubmissionId = 1000;

app.MapGet("/", () =>
    $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");

app.MapPost("/api/submissions", async (
    HttpRequest httpRequest,
    GradingService.GradingServiceClient gradingClient,
    CancellationToken requestAborted) =>
{
    if (httpRequest.ContentType is null ||
        !httpRequest.ContentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase))
    {
        return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    }

    SubmitAssignmentRequest? request;
    try
    {
        request = await JsonSerializer.DeserializeAsync<SubmitAssignmentRequest>(
            httpRequest.Body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web),
            requestAborted);
    }
    catch (JsonException)
    {
        return Results.BadRequest(new { error = "JSON khong hop le." });
    }

    if (request is null)
    {
        return Results.BadRequest(new { error = "Body khong duoc de trong." });
    }

    var submission = new StoredSubmission(
        Interlocked.Increment(ref nextSubmissionId),
        request.AssignmentId,
        request.StudentId ?? string.Empty,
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
            cancellationToken: requestAborted);

        return Results.Ok(new SubmissionResult(
            submission.SubmissionId,
            reply.Score,
            reply.Feedback,
            reply.Grader));
    }
    catch (RpcException exception)
    {
        return Results.Problem(
            title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {exception.StatusCode}: {exception.Status.Detail}",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();

public sealed record SubmitAssignmentRequest(
    int AssignmentId,
    string? StudentId,
    string? AnswerText);

public sealed record StoredSubmission(
    int SubmissionId,
    int AssignmentId,
    string StudentId,
    string AnswerText);

public sealed record SubmissionResult(
    int SubmissionId,
    int Score,
    string Feedback,
    string Grader);
