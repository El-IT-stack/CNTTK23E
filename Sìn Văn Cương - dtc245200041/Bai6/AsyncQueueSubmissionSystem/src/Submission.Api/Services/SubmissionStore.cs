using System.Collections.Concurrent;

namespace Submission.Api.Services;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, string> _statuses = new();
    private int _currentId = 1000;

    public int CreateSubmission()
    {
        int submissionId = Interlocked.Increment(ref _currentId);
        _statuses[submissionId] = "Processing";
        return submissionId;
    }

    public bool TryGetStatus(int submissionId, out string status)
    {
        return _statuses.TryGetValue(submissionId, out status!);
    }

    public bool UpdateStatus(int submissionId, string status)
    {
        if (!_statuses.ContainsKey(submissionId))
        {
            return false;
        }

        _statuses[submissionId] = status;
        return true;
    }
}
