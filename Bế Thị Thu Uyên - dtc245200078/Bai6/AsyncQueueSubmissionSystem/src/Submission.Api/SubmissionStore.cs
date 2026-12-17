using System.Collections.Concurrent;

namespace Submission.Api;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, string> _statuses = new();
    private int _currentId;

    public int CreateProcessingSubmission()
    {
        var id = Interlocked.Increment(ref _currentId);
        _statuses[id] = "Processing";
        return id;
    }

    public string? GetStatus(int submissionId)
        => _statuses.TryGetValue(submissionId, out var status) ? status : null;

    public bool TrySetStatus(int submissionId, string status)
        => _statuses.TryUpdate(submissionId, status, _statuses.GetValueOrDefault(submissionId) ?? "Processing");
}