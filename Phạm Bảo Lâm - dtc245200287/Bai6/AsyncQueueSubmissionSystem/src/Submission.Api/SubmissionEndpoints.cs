using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Submission.Api.Services;

namespace Submission.Api;

public static class SubmissionEndpoints
{
    public static void MapSubmissionEndpoints(this WebApplication app)
    {
        app.MapGet("/", () => TypedResults.Ok(new
            {
                service = "EduSubmit asynchronous submission API",
                status = "Running"
            }))
            .WithName("GetServiceInfo")
            .WithSummary("Get service information");

        app.MapPost("/api/submissions", async Task<IResult> (
                HttpRequest httpRequest,
                SubmissionStore store,
                RabbitMqPublisher publisher,
                CancellationToken cancellationToken) =>
            {
                SubmitAssignmentRequest? request;
                try
                {
                    request = await JsonSerializer.DeserializeAsync<SubmitAssignmentRequest>(
                        httpRequest.Body,
                        new JsonSerializerOptions(JsonSerializerDefaults.Web),
                        cancellationToken: cancellationToken);
                }
                catch (JsonException)
                {
                    return TypedResults.BadRequest(new { error = "Request body must be valid JSON." });
                }

                if (request is null ||
                    string.IsNullOrWhiteSpace(request.StudentId) ||
                    string.IsNullOrWhiteSpace(request.AnswerText))
                {
                    return TypedResults.BadRequest(new
                    {
                        error = "studentId and answerText are required and cannot be empty."
                    });
                }

                if (request.Priority is < 1 or > 3)
                {
                    return TypedResults.BadRequest(new { error = "priority must be between 1 and 3." });
                }

                var submissionId = store.AllocateSubmissionId();
                var message = new GradingJobMessage(
                    submissionId,
                    request.AssignmentId,
                    request.StudentId,
                    request.AnswerText,
                    DateTimeOffset.UtcNow,
                    request.Priority);
                var statusUrl = $"/api/submissions/{submissionId}";
                await publisher.PublishAsync(message, cancellationToken);
                store.MarkProcessing(submissionId);

                return TypedResults.Accepted(
                    statusUrl,
                    new SubmissionAcceptedResponse(submissionId, "Processing", statusUrl));
            })
            .WithName("SubmitAssignment")
            .WithSummary("Queue an assignment for background grading")
            .WithDescription("Accepts valid work and publishes a persistent grading job.")
            .Produces<SubmissionAcceptedResponse>(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status400BadRequest);

        app.MapGet("/api/submissions/{submissionId:int}",
                Results<Ok<SubmissionStatusResponse>, NotFound> (
                    int submissionId,
                    SubmissionStore store) =>
                    store.TryGetStatus(submissionId, out var status)
                        ? TypedResults.Ok(new SubmissionStatusResponse(submissionId, status))
                        : TypedResults.NotFound())
            .WithName("GetSubmissionStatus")
            .WithSummary("Get a submission's in-memory status")
            .Produces<SubmissionStatusResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);
    }
}
