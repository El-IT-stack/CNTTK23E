using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class GradeStore
{
    private readonly List<GradeRecord> _records = new();
    private readonly object _lock = new();

    public void Add(GradeRecord record)
    {
        lock (_lock)
        {
            _records.Add(record);
        }
    }

    public List<GradeRecord> History(string studentId)
    {
        lock (_lock)
        {
            return _records.Where(r => r.StudentId == studentId).ToList();
        }
    }
}