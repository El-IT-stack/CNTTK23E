using System.Collections.Concurrent;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class SubmissionHistoryStore
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<GradeRecord>> _records =
        new(StringComparer.OrdinalIgnoreCase);

    public void Add(GradeRecord record)
    {
        var records = _records.GetOrAdd(record.StudentId, static _ => new ConcurrentQueue<GradeRecord>());
        records.Enqueue(record);
    }

    public IReadOnlyCollection<GradeRecord> Read(string studentId) =>
        _records.TryGetValue(studentId, out var records)
            ? records.ToArray()
            : Array.Empty<GradeRecord>();
}
