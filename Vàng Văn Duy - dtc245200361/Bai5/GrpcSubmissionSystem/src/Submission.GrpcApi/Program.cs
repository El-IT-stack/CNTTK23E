using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Http.HttpResults;

var builder = WebApplication.CreateBuilder(args);
var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(provider.GetRequiredService<GrpcChannel>()));
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapPost(
        "/api/submissions",
        async Task<Results<Ok<SubmissionResult>, ProblemHttpResult>> (
            SubmitAssignmentRequest request,
            GradingService.GradingServiceClient gradingClient,
            CancellationToken cancellationToken) =>
        {
            const int submissionId = 1001;

            try
            {
                var reply = await gradingClient.GradeSubmissionAsync(
                    new GradeSubmissionRequest
                    {
                        SubmissionId = submissionId,
                        AssignmentId = request.AssignmentId,
                        StudentId = request.StudentId,
                        AnswerText = request.AnswerText
                    },
                    deadline: DateTime.UtcNow.AddSeconds(3),
                    cancellationToken: cancellationToken);

                return TypedResults.Ok(new SubmissionResult(
                    reply.SubmissionId,
                    reply.Score,
                    reply.Feedback,
                    reply.Grader));
            }
            catch (RpcException exception)
            {
                return TypedResults.Problem(
                    title: "Dich vu cham bai khong phan hoi",
                    detail: $"gRPC {exception.StatusCode}: {exception.Status.Detail}",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        })
    .WithName("SubmitAssignment")
    .WithSummary("Submit an assignment and receive its grade")
    .WithDescription("Stores a submission and forwards it to the grading gRPC service.")
    .Produces<SubmissionResult>(StatusCodes.Status200OK)
    .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

app.Run();

/// <summary>Details of an assignment submission sent for grading.</summary>
public sealed record SubmitAssignmentRequest(
    int AssignmentId,
    string StudentId,
    string AnswerText);

/// <summary>Grading result returned for a submitted assignment.</summary>
public sealed record SubmissionResult(
    int SubmissionId,
    int Score,
    string Feedback,
    string Grader);
