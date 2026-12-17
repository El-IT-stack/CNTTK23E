using System.Collections.Concurrent;

namespace Submission.Api.Services;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, string> _statuses = new();
    private int _lastSubmissionId = 1000;

    public int AllocateSubmissionId() => Interlocked.Increment(ref _lastSubmissionId);

    public void MarkProcessing(int submissionId) => _statuses[submissionId] = "Processing";

    public bool TryGetStatus(int submissionId, out string status) =>
        _statuses.TryGetValue(submissionId, out status!);
}
