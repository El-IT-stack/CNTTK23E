using System.Collections.Concurrent;
using EduSubmit.Contracts;

namespace Submission.Api.Services;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<Guid, SubmissionStatusResponse> _submissions = new();

    public void AddQueued(GradingJobMessage job)
    {
        _submissions[job.SubmissionId] = new SubmissionStatusResponse(
            job.SubmissionId,
            job.StudentId,
            job.AssignmentId,
            job.Priority,
            "Queued",
            null,
            null,
            job.SubmittedAtUtc,
            null);
    }

    public void MarkCompleted(GradingResultMessage result)
    {
        _submissions.AddOrUpdate(
            result.SubmissionId,
            _ => new SubmissionStatusResponse(
                result.SubmissionId,
                result.StudentId,
                "Unknown",
                result.Priority,
                "Completed",
                result.Score,
                result.Feedback,
                result.GradedAtUtc,
                result.GradedAtUtc),
            (_, existing) => existing with
            {
                Status = "Completed",
                Score = result.Score,
                Feedback = result.Feedback,
                GradedAtUtc = result.GradedAtUtc
            });
    }

    public bool TryGet(Guid id, out SubmissionStatusResponse? status) =>
        _submissions.TryGetValue(id, out status);
}

