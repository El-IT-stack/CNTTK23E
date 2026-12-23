using EduSubmit.Grpc;
using Grpc.Core;
using System.Collections.Concurrent;

namespace Grading.GrpcService.Services;

public sealed class GradingService
    : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private static readonly ConcurrentQueue<GradeRecord>
        history = new();

    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request,
        ServerCallContext context)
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

        // Luu lich su cham bai
        history.Enqueue(new GradeRecord
        {
            SubmissionId = request.SubmissionId,
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId,
            Score = score,
            Feedback = feedback,
            GradedAt = DateTime.UtcNow.ToString("O")
        });

        Console.WriteLine(
            $"[Grading] cham bai {request.SubmissionId} cua {request.StudentId}: {score} diem");

        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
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
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Thieu student_id."));
        }

        var reply = new HistoryReply
        {
            StudentId = request.StudentId
        };

        reply.Records.AddRange(
            history.Where(r => r.StudentId == request.StudentId));

        return Task.FromResult(reply);
    }
}