using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradingService(GradeStore store)
    : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request,
        ServerCallContext context)
    {
        var submissionId = request.SubmissionId > 0
            ? request.SubmissionId
            : store.NextSubmissionId();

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

        if (!string.IsNullOrWhiteSpace(request.StudentId) &&
            !string.Equals(request.StudentId, "BENCH", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"[Grading] cham bai {submissionId} cua {request.StudentId}: {score} diem");

            store.Add(new GradeRecord
            {
                SubmissionId = submissionId,
                AssignmentId = request.AssignmentId,
                StudentId = request.StudentId,
                Score = score,
                Feedback = feedback,
                GradedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            });
        }

        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = submissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        });
    }

    // BT1 (Bat buoc): Unary tra lich su cham diem cua sinh vien
    public override Task<HistoryReply> GetSubmissionHistory(
        HistoryRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId))
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument, "Thieu student_id."));
        }

        var reply = new HistoryReply { StudentId = request.StudentId };
        reply.Records.AddRange(store.History(request.StudentId));
        return Task.FromResult(reply);
    }

    // BT2: Server streaming day bai vua cham theo thoi gian thuc cho dung sinh vien
    public override async Task WatchSubmissions(
        WatchRequest request,
        IServerStreamWriter<GradeRecord> responseStream,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId))
        {
            throw new RpcException(new Status(
                StatusCode.InvalidArgument, "Thieu student_id."));
        }

        var (id, reader) = store.Subscribe(request.StudentId);
        try
        {
            await foreach (var record in reader.ReadAllAsync(context.CancellationToken))
            {
                await responseStream.WriteAsync(record, context.CancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // May khach dong luong hoac het deadline
        }
        finally
        {
            store.Unsubscribe(id);
        }
    }
}
