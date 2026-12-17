using System.Collections.Concurrent;

namespace Submission.Api;

/// <summary>
/// Lưu trữ trạng thái bài nộp trong bộ nhớ (an toàn đa luồng với ConcurrentDictionary và Interlocked).
/// </summary>
public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, string> _statuses = new();
    private int _nextId = 1000;

    public int CreateProcessingSubmission()
    {
        var id = Interlocked.Increment(ref _nextId);
        _statuses[id] = "Processing";
        return id;
    }

    public string? GetStatus(int submissionId) =>
        _statuses.TryGetValue(submissionId, out var status) ? status : null;

    public void Remove(int submissionId) =>
        _statuses.TryRemove(submissionId, out _);
}
