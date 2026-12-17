using System.Collections.Concurrent;
using EduSubmit.Grpc;
using Grpc.Core;
namespace Grading.GrpcService.Services;
public sealed class GradingService : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private static readonly ConcurrentBag<GradeRecord> _history = new();
    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request, ServerCallContext context)
    {
        var normalizedAnswer = request.AnswerText.Trim();
        var score = normalizedAnswer.Length switch
        {
            >= 80 => 10,
            >= 40 => 8,
            >= 12 => 6,
            _ => 3
        };
        var feedback = score >= 8
            ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
            : "Bai nop can bo sung lap luan va vi du cu the hon.";
        _history.Add(new GradeRecord
        {
            SubmissionId = request.SubmissionId,
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId,
            Score = score,
            Feedback = feedback,
            GradedAt = DateTime.UtcNow.ToString("O")
        });
        Console.WriteLine($"[Grading] cham bai {request.SubmissionId} cua {request.StudentId}: {score} diem");
        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        });
    }
    public override Task<HistoryReply> GetSubmissionHistory(
        HistoryRequest request, ServerCallContext context)
    {
        var reply = new HistoryReply { StudentId = request.StudentId };
        var studentRecords = _history
            .Where(r => r.StudentId == request.StudentId)
            .OrderBy(r => r.SubmissionId);
        reply.Records.AddRange(studentRecords);
        return Task.FromResult(reply);
    }
}
