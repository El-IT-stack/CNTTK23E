using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradeStore
{
    private readonly object gate = new();
    private readonly List<GradeRecord> records = [];

    public void Add(GradeRecord record)
    {
        lock (gate) records.Add(record.Clone());
    }

    public GradeRecord[] History(string studentId)
    {
        lock (gate)
            return records.Where(r => r.StudentId == studentId).Select(r => r.Clone()).ToArray();
    }
}

public sealed class GradingService(GradeStore store)
    : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Thieu student_id."));
        context.CancellationToken.ThrowIfCancellationRequested();
        var score = request.AnswerText.Trim().Length switch
        {
            >= 80 => 10,
            >= 40 => 8,
            >= 12 => 6,
            _ => 3
        };
        var feedback = score >= 8
            ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
            : "Bai nop can bo sung lap luan va vi du cu the hon.";
        store.Add(new GradeRecord
        {
            SubmissionId = request.SubmissionId, AssignmentId = request.AssignmentId,
            StudentId = request.StudentId, Score = score, Feedback = feedback,
            GradedAt = DateTimeOffset.UtcNow.ToString("O")
        });
        Console.WriteLine($"[Grading] cham bai {request.SubmissionId} cua {request.StudentId}: {score} diem");
        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId, Score = score,
            Feedback = feedback, Grader = "Grading.GrpcService"
        });
    }

    public override Task<HistoryReply> GetSubmissionHistory(HistoryRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Thieu student_id."));
        var reply = new HistoryReply { StudentId = request.StudentId };
        reply.Records.AddRange(store.History(request.StudentId));
        return Task.FromResult(reply);
    }
}
