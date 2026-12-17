using System.Collections.Concurrent;

namespace Submission.Api;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, string> statuses = new();
    private int lastId = 1000;

    public int CreateProcessingSubmission()
    {
        var id = Interlocked.Increment(ref lastId);
        statuses[id] = "Processing";
        return id;
    }

    public string? GetStatus(int id) => statuses.GetValueOrDefault(id);
}
