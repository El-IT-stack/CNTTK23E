using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradingService : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private readonly GradeHistoryStore store;

    public GradingService(GradeHistoryStore store)
    {
        this.store = store;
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
            _ => 3
        };

        var feedback = score >= 8
            ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
            : "Bai nop can bo sung lap luan va vi du cu the hon.";

        // Ma SV "BENCH" dung cho BT3 (so sanh 100 lan cong bang, khong ghi log va khong luu lich su)
        if (!string.Equals(request.StudentId, "BENCH", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"[Grading] cham bai {request.SubmissionId} cua {request.StudentId}: {score} diem");

            store.AddAndPublish(new GradeRecord
            {
                SubmissionId = request.SubmissionId,
                AssignmentId = request.AssignmentId,
                StudentId = request.StudentId,
                Score = score,
                Feedback = feedback,
                GradedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            });
        }

        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        });
    }

    // BT1 (Bat buoc): tra lich su bai cham theo student_id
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

    // BT2 (Nang cao): server streaming theo doi bai vua cham cua dung sinh vien
    public override async Task WatchSubmissions(
        WatchRequest request,
        IServerStreamWriter<GradeRecord> responseStream,
        ServerCallContext context)
    {
        var (id, reader) = store.Subscribe(request.StudentId);
        try
        {
            await foreach (var record in reader.ReadAllAsync(context.CancellationToken))
            {
                await responseStream.WriteAsync(record);
            }
        }
        catch (OperationCanceledException)
        {
            // May khach huy luong hoac het deadline
        }
        finally
        {
            store.Unsubscribe(id);
        }
    }
}
