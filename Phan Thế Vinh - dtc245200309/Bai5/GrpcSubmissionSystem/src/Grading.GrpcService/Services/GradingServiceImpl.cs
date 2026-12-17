using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public class SubmissionHistoryStore
{
    private int _nextId = 1000;
    private readonly List<GradeRecord> _records = new();
    private readonly object _lock = new();

    public int NextSubmissionId() => Interlocked.Increment(ref _nextId);

    public void Add(GradeRecord record)
    {
        lock (_lock)
        {
            _records.Add(record);
        }
    }

    public IReadOnlyList<GradeRecord> GetByStudent(string studentId)
    {
        lock (_lock)
        {
            return _records
                .Where(r => string.Equals(r.StudentId, studentId, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }
}

public class GradingServiceImpl(SubmissionHistoryStore store) : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request,
        ServerCallContext context)
    {
        var trimmed = (request.AnswerText ?? string.Empty).Trim();
        var (score, feedback) = trimmed.Length switch
        {
            >= 80 => (10, "Xuat sac: Cau tra loi day du va chi tiet."),
            >= 40 => (8, "Kha tot: Noi dung ro rang, co the mo rong them."),
            >= 12 => (6, "Dat yeu cau: Cau tra loi con ngan."),
            _ => (3, "Chua dat: Cau tra loi qua ngan, can bo sung.")
        };

        var submissionId = request.SubmissionId > 0
            ? request.SubmissionId
            : store.NextSubmissionId();

        var record = new GradeRecord
        {
            SubmissionId = submissionId,
            AssignmentId = request.AssignmentId ?? string.Empty,
            StudentId = request.StudentId ?? string.Empty,
            Score = score,
            Feedback = feedback,
            GradedAt = DateTime.UtcNow.ToString("O")
        };

        store.Add(record);

        Console.WriteLine($"[Grading] cham bai #{submissionId} | SV={record.StudentId} | BT={record.AssignmentId} | Diem={score}");

        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = submissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        });
    }

    public override Task<HistoryReply> GetSubmissionHistory(
        HistoryRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "student_id khong duoc de trong."));
        }

        var reply = new HistoryReply
        {
            StudentId = request.StudentId
        };
        reply.Records.AddRange(store.GetByStudent(request.StudentId));

        return Task.FromResult(reply);
    }
}

