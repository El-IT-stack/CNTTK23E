using System.Collections.Concurrent;
using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradingService : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private static readonly ConcurrentQueue<(string StudentId, GradeSubmissionReply Reply)> History = new();

    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request, ServerCallContext context)
    {
        var normalizedAnswer = (request.AnswerText ?? "").Trim();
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

        Console.WriteLine($"[Grading] cham bai {request.SubmissionId} cua {request.StudentId}: {score} diem");

        var reply = new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        };

        History.Enqueue((request.StudentId ?? "", reply));
        return Task.FromResult(reply);
    }

    public override Task<HistoryReply> GetSubmissionHistory(
        HistoryRequest request, ServerCallContext context)
    {
        var filter = (request.StudentId ?? "").Trim();
        var reply = new HistoryReply();

        foreach (var (studentId, item) in History)
        {
            if (string.IsNullOrEmpty(filter) ||
                string.Equals(studentId, filter, StringComparison.OrdinalIgnoreCase))
            {
                reply.Items.Add(item);
            }
        }

        Console.WriteLine($"[Grading] tra lich su cho '{(string.IsNullOrEmpty(filter) ? "ALL" : filter)}': {reply.Items.Count} bai");
        return Task.FromResult(reply);
    }
}
