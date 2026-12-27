using System.Collections.Concurrent;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class SubmissionStore
{
    private readonly ConcurrentBag<GradeRecord> _records = new();

    public void Add(GradeRecord record) => _records.Add(record);

    public IEnumerable<GradeRecord> History(string studentId) =>
        _records
            .Where(r => r.StudentId.Equals(studentId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.SubmissionId);
}