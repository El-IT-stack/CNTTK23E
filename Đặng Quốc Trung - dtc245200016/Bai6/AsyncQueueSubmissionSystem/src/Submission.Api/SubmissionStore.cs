using System.Collections.Concurrent;

namespace Submission.Api;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, string> _statuses = new();
    private int _nextSubmissionId = 1000;

    public int Create()
    {
        var submissionId = Interlocked.Increment(ref _nextSubmissionId);
        _statuses[submissionId] = "Processing";
        return submissionId;
    }

    public bool TryGetStatus(int submissionId, out string status) =>
        _statuses.TryGetValue(submissionId, out status!);

    public void MarkFailed(int submissionId) => _statuses[submissionId] = "PublishFailed";
}
