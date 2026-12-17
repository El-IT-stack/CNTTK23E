using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class GradeStore
{
    private readonly List<GradeRecord> records = [];
    private readonly object gate = new();

    public void Add(GradeRecord record)
    {
        lock (gate)
        {
            records.Add(record.Clone());
        }
    }

    public GradeRecord[] History(string studentId)
    {
        lock (gate)
        {
            return records
                .Where(record => record.StudentId == studentId)
                .Select(record => record.Clone())
                .ToArray();
        }
    }
}
