using System.Collections.Concurrent;
using EduSubmit.Contracts;

namespace Submission.Api;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, string> _statuses = new();
    private int _lastSubmissionId = StudentInfo.SubmissionIdBase;

    public int CreateProcessing()
    {
        var submissionId = Interlocked.Increment(ref _lastSubmissionId);
        _statuses[submissionId] = "Processing";
        return submissionId;
    }

    public bool TryGetStatus(int submissionId, out string status) =>
        _statuses.TryGetValue(submissionId, out status!);
}
