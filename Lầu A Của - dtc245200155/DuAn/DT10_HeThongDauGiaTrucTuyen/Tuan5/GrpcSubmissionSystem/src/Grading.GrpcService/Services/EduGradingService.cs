using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public class EduGradingService : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private static readonly List<SubmissionHistoryItem> History = [];
    private static readonly object HistoryLock = new();

    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request,
        ServerCallContext context)
    {
        Console.WriteLine($"[Grading] cham bai {request.SubmissionId}");

        var trimmedLength = (request.AnswerText ?? string.Empty).Trim().Length;
        var (score, feedback) = trimmedLength switch
        {
            >= 80 => (10, "Xuat sac: cau tra loi day du va chi tiet."),
            >= 40 => (8, "Tot: cau tra loi ro rang, dat yeu cau."),
            >= 12 => (6, "Dat: cau tra loi ngan, can bo sung them."),
            _     => (3, "Chua dat: cau tra loi qua ngan.")
        };

        var reply = new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        };

        lock (HistoryLock)
        {
            History.Add(new SubmissionHistoryItem
            {
                SubmissionId = request.SubmissionId,
                AssignmentId = request.AssignmentId,
                StudentId = request.StudentId,
                Score = score,
                Feedback = feedback,
                Grader = reply.Grader,
                GradedAt = DateTimeOffset.UtcNow.ToString("O")
            });
        }

        return Task.FromResult(reply);
    }

    public override Task<SubmissionHistoryReply> GetSubmissionHistory(
        SubmissionHistoryRequest request,
        ServerCallContext context)
    {
        var reply = new SubmissionHistoryReply();
        lock (HistoryLock)
        {
            var query = string.IsNullOrWhiteSpace(request.StudentId)
                ? History
                : History.Where(h => string.Equals(
                    h.StudentId,
                    request.StudentId.Trim(),
                    StringComparison.OrdinalIgnoreCase));

            reply.Items.AddRange(query);
        }

        return Task.FromResult(reply);
    }
}
