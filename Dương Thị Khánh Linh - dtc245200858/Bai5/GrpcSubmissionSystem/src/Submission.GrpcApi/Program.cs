
using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);

// Lay dia chi GradingService tu appsettings.json
var gradingUrl = builder.Configuration["GradingUrl"]
    ?? "http://localhost:5101";

// Dang ky GrpcChannel
builder.Services.AddSingleton(_ =>
    GrpcChannel.ForAddress(gradingUrl));

// Dang ky GradingServiceClient
builder.Services.AddSingleton(provider =>
{
    var channel = provider.GetRequiredService<GrpcChannel>();
    return new GradingService.GradingServiceClient(channel);
});

var app = builder.Build();

app.MapGet("/", () => "Submission gRPC API is running!");

// API nhan bai nop va goi dich vu cham diem bang gRPC
app.MapPost("/api/submissions", async (
    SubmissionRequest request,
    GradingService.GradingServiceClient gradingClient) =>
{
    if (string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new
        {
            message = "AnswerText khong duoc de trong."
        });
    }
    var grpcRequest = new GradeSubmissionRequest
    {
        SubmissionId = 1001,
        AssignmentId = request.AssignmentId,
        StudentId = request.StudentId,
        AnswerText = request.AnswerText
    };

    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(
            grpcRequest,
            deadline: DateTime.UtcNow.AddSeconds(3));

        return Results.Ok(new SubmissionResult(
            reply.SubmissionId,
            reply.Score,
            reply.Feedback,
            reply.Grader));
    }
    catch (RpcException ex)
    {
        return Results.Problem(
            title: "Grading service unavailable",
            detail: ex.Status.Detail,
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();

record SubmissionRequest(
    int AssignmentId,
    string StudentId,
    string AnswerText);

record SubmissionResult(
    int SubmissionId,
    int Score,
    string Feedback,
    string Grader);
