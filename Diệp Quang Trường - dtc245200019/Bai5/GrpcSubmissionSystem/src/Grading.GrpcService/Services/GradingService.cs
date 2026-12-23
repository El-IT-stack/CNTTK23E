using System.Collections.Concurrent;
using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradeHistoryStore
{
    private readonly ConcurrentDictionary<string, List<GradeRecord>> _recordsByStudent =
        new(StringComparer.OrdinalIgnoreCase);

    public void Add(GradeRecord record)
    {
        var list = _recordsByStudent.GetOrAdd(record.StudentId, _ => []);
        lock (list)
        {
            list.Add(record);
        }
    }

    public IReadOnlyList<GradeRecord> GetHistory(string studentId)
    {
        if (!_recordsByStudent.TryGetValue(studentId.Trim(), out var list))
            return [];

        lock (list)
        {
            return list.ToList();
        }
    }
}

public sealed class GradingServiceImpl : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private readonly GradeHistoryStore _store;

    public GradingServiceImpl(GradeHistoryStore store)
    {
        _store = store;
    }

    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request,
        ServerCallContext context)
    {
        var normalizedAnswer = (request.AnswerText ?? string.Empty).Trim();
        var score = normalizedAnswer.Length switch
        {
            >= 80 => 10,
            >= 40 => 8,
            >= 12 => 6,
            _     => 3
        };

        var feedback = score >= 8
            ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
            : "Bai nop can bo sung lap luan va vi du cu the hon.";

        var record = new GradeRecord
        {
            SubmissionId = request.SubmissionId,
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId,
            Score = score,
            Feedback = feedback,
            GradedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm:ss")
        };

        _store.Add(record);
        Console.WriteLine($"[Grading] cham bai {request.SubmissionId} cua {request.StudentId}: {score} diem");

        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        });
    }

    // BT1 (Bat buoc - Slide 60): Tra lich su cac luot da cham theo student_id
    public override Task<HistoryReply> GetSubmissionHistory(
        HistoryRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Thieu student_id."));

        var reply = new HistoryReply { StudentId = request.StudentId.Trim() };
        reply.Records.AddRange(_store.GetHistory(request.StudentId));
        return Task.FromResult(reply);
    }
}
