using Microsoft.AspNetCore.Http.HttpResults;
using Submission.Api.Models;
using Submission.Api.Services;

namespace Submission.Api.Endpoints;

public static class SubmissionEndpoints
{
    public static IEndpointRouteBuilder MapSubmissionEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/submissions").WithTags("Submissions");

        group.MapPost("/", async Task<Results<Accepted<SubmissionAcceptedResponse>, ProblemHttpResult>> (
                SubmitSubmissionRequest request,
                ISubmissionService submissions,
                CancellationToken cancellationToken) =>
            {
                if (request.AssignmentId <= 0)
                {
                    return TypedResults.Problem(
                        title: "Invalid submission",
                        detail: "assignmentId must be greater than zero.",
                        statusCode: StatusCodes.Status400BadRequest);
                }

                if (string.IsNullOrWhiteSpace(request.StudentId))
                {
                    return TypedResults.Problem(
                        title: "Invalid submission",
                        detail: "studentId is required.",
                        statusCode: StatusCodes.Status400BadRequest);
                }

                if (string.IsNullOrWhiteSpace(request.AnswerText))
                {
                    return TypedResults.Problem(
                        title: "Invalid submission",
                        detail: "answerText is required.",
                        statusCode: StatusCodes.Status400BadRequest);
                }

                if (request.Priority is < 1 or > 3)
                {
                    return TypedResults.Problem(
                        title: "Invalid priority",
                        detail: "priority must be between 1 and 3.",
                        statusCode: StatusCodes.Status400BadRequest);
                }

                try
                {
                    var response = await submissions.SubmitAsync(request, cancellationToken);
                    return TypedResults.Accepted(
                        $"/api/submissions/{response.SubmissionId}",
                        response);
                }
                catch (QueueUnavailableException)
                {
                    return TypedResults.Problem(
                        title: "Grading queue unavailable",
                        detail: "The submission was not queued. Retry the request when RabbitMQ is available.",
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                }
            })
            .WithName("SubmitAssignment")
            .WithSummary("Queue an assignment for asynchronous grading")
            .WithDescription("Returns HTTP 202 after the durable grading job has been published.")
            .Produces<SubmissionAcceptedResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/{submissionId:guid}", Results<Ok<SubmissionStatusResponse>, ProblemHttpResult> (
                Guid submissionId,
                ISubmissionService submissions,
                CancellationToken cancellationToken) =>
            {
                var response = submissions.GetStatus(submissionId);
                return response is null
                    ? TypedResults.Problem(
                        title: "Submission not found",
                        detail: $"No submission exists with id {submissionId}.",
                        statusCode: StatusCodes.Status404NotFound)
                    : TypedResults.Ok(response);
            })
            .WithName("GetSubmissionStatus")
            .WithSummary("Get asynchronous grading status")
            .WithDescription("Returns the current in-memory status and score when grading has completed.")
            .Produces<SubmissionStatusResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return routes;
    }
}
