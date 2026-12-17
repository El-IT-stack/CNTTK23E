using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradingService(GradeHistoryStore store) : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private const string GraderName = "Grading.GrpcService";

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
            _ => 3
        };

        var feedback = score >= 8
            ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
            : "Bai nop can bo sung lap luan va vi du cu the hon.";

        var studentId = request.StudentId ?? string.Empty;
        var submissionId = store.SaveRecord(
            request.SubmissionId,
            request.AssignmentId,
            studentId,
            score,
            feedback);

        Console.WriteLine($"[Grading] cham bai {submissionId} cua {studentId}: {score} diem");

        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = submissionId,
            Score = score,
            Feedback = feedback,
            Grader = GraderName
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
        reply.Records.AddRange(store.History(request.StudentId));
        return Task.FromResult(reply);
    }
}
