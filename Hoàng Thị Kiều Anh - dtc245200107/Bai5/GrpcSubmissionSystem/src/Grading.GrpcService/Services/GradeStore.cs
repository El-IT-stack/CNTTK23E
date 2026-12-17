using System.Collections.Concurrent;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class GradeStore
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<GradeRecord>> records = new(StringComparer.Ordinal);

    public void Add(GradeRecord record)
        => records.GetOrAdd(record.StudentId, _ => new ConcurrentQueue<GradeRecord>()).Enqueue(record);

    public GradeRecord[] History(string studentId)
        => records.TryGetValue(studentId, out var history) ? history.ToArray() : [];
}
