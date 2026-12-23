using System.Collections.Concurrent;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class SubmissionHistoryStore
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<GradeRecord>> _records =
        new(StringComparer.Ordinal);

    public void Add(GradeRecord record)
    {
        var queue = _records.GetOrAdd(
            record.StudentId,
            static _ => new ConcurrentQueue<GradeRecord>());
        queue.Enqueue(record.Clone());
    }

    public IReadOnlyList<GradeRecord> History(string studentId)
    {
        if (!_records.TryGetValue(studentId, out var queue))
        {
            return [];
        }

        return queue.Select(static record => record.Clone()).ToArray();
    }
}
