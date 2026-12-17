using System.Collections.Concurrent;
using EduSubmit.Contracts;

namespace Submission.Api;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, SubmissionStatusResponse> _submissions = new();
    private int _nextId = 1000;

    public int CreateProcessingSubmission()
    {
        var id = Interlocked.Increment(ref _nextId);
        _submissions[id] = new SubmissionStatusResponse(id, "Processing");
        return id;
    }

    public bool Remove(int id) => _submissions.TryRemove(id, out _);

    public SubmissionStatusResponse? GetStatus(int id) => _submissions.GetValueOrDefault(id);
}

