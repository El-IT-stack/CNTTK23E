
using System.Collections.Concurrent;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class GradingStore
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<GradeRecord>>
        _records = new();

    public void Add(GradeRecord record)
    {
        var studentRecords = _records.GetOrAdd(
            record.StudentId,
            _ => new ConcurrentQueue<GradeRecord>());

        studentRecords.Enqueue(record);
    }

    public IReadOnlyCollection<GradeRecord> History(string studentId)
    {
        if (!_records.TryGetValue(studentId, out var records))
        {
            return Array.Empty<GradeRecord>();
        }

        return records.ToArray();
    }
}
