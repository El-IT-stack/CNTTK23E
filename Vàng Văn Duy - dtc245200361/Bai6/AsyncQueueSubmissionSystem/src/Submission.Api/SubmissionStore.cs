using System.Collections.Concurrent;
using EduSubmit.Contracts;

namespace Submission.Api;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<Guid, SubmissionStatus> _submissions = new();

    public void Add(SubmissionStatus status) => _submissions[status.SubmissionId] = status;

    public bool TryGet(Guid id, out SubmissionStatus? status) => _submissions.TryGetValue(id, out status);

    public void Remove(Guid id) => _submissions.TryRemove(id, out _);

    public void Complete(GradingResult result)
    {
        if (_submissions.TryGetValue(result.SubmissionId, out var current))
        {
            _submissions[result.SubmissionId] = current with
            {
                Status = "graded",
                Score = result.Score,
                Feedback = result.Feedback,
                Grader = result.Grader,
                CompletedAt = result.CompletedAt
            };
        }
    }
}
