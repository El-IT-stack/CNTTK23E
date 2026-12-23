using Submission.Api.Models;

namespace Submission.Api.Services;

public sealed class SubmissionService(
    SubmissionStore store,
    SubmissionPublisher publisher) : ISubmissionService
{
    public async Task<SubmissionAcceptedResponse> SubmitAsync(
        SubmitSubmissionRequest request,
        CancellationToken cancellationToken)
    {
        var submissionId = Guid.NewGuid();
        var submittedAtUtc = DateTimeOffset.UtcNow;
        var status = new SubmissionStatusResponse(
            submissionId,
            "Queued",
            request.Priority,
            null,
            null,
            submittedAtUtc,
            null);
        store.Add(status);

        try
        {
            await publisher.PublishAsync(
                submissionId,
                request.AssignmentId,
                request.StudentId!,
                request.AnswerText!,
                request.Priority,
                submittedAtUtc,
                cancellationToken);
        }
        catch
        {
            store.Remove(submissionId);
            throw;
        }

        return new SubmissionAcceptedResponse(
            submissionId,
            status.Status,
            $"/api/submissions/{submissionId}",
            request.Priority);
    }

    public SubmissionStatusResponse? GetStatus(Guid submissionId) =>
        store.Get(submissionId);
}
