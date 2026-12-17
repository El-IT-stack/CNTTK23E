using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradingService
    : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private readonly GradeStore store;

    public GradingService(GradeStore store)
    {
        this.store = store;
    }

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

        Console.WriteLine(
            $"[Grading] cham bai {request.SubmissionId} " +
            $"cua {request.StudentId}: {score} diem");

        store.Add(new GradeRecord
        {
            SubmissionId = request.SubmissionId,
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId,
            Score = score,
            Feedback = feedback,
            GradedAt = DateTime.UtcNow.ToString("O")
        });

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

        reply.Records.AddRange(store.History(request.StudentId));

        return Task.FromResult(reply);
    }
}
