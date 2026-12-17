using System.Globalization;
using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradingService : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private readonly SubmissionHistoryStore _history;

    public GradingService(SubmissionHistoryStore history)
    {
        _history = history;
    }

    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request,
        ServerCallContext context)
    {
        var studentId = request.StudentId.Trim();
        if (request.SubmissionId <= 0 || request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(studentId))
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Ma bai nop, ma bai tap va ma sinh vien phai hop le."));
        }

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

        var reply = new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        };

        _history.Add(new GradeRecord
        {
            SubmissionId = request.SubmissionId,
            AssignmentId = request.AssignmentId,
            StudentId = studentId,
            Score = score,
            Feedback = feedback,
            GradedAt = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
        });

        Console.WriteLine($"[Grading] cham bai {request.SubmissionId} cua {studentId}: {score} diem");
        return Task.FromResult(reply);
    }

    public override Task<HistoryReply> GetSubmissionHistory(
        HistoryRequest request,
        ServerCallContext context)
    {
        var studentId = request.StudentId.Trim();
        if (string.IsNullOrWhiteSpace(studentId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "StudentId khong duoc de trong."));
        }

        var reply = new HistoryReply { StudentId = studentId };
        reply.Records.AddRange(_history.Read(studentId));
        return Task.FromResult(reply);
    }
}
