using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradingService : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private readonly SubmissionStore store;

    public GradingService(SubmissionStore store)
    {
        this.store = store;
    }

    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request,
        ServerCallContext context)
    {
        if (request.SubmissionId <= 0 || request.AssignmentId <= 0)
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "submission_id va assignment_id phai lon hon 0."));

        if (string.IsNullOrWhiteSpace(request.StudentId))
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Thieu student_id."));

        var normalizedAnswer = request.AnswerText?.Trim() ?? string.Empty;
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

        var record = new GradeRecord
        {
            SubmissionId = request.SubmissionId,
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId,
            Score = score,
            Feedback = feedback,
            GradedAt = DateTimeOffset.UtcNow.ToString("O")
        };
        store.Add(record);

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
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Thieu student_id."));

        var reply = new HistoryReply { StudentId = request.StudentId };
        reply.Records.Add(store.History(request.StudentId));
        return Task.FromResult(reply);
    }

    public override async Task WatchSubmissions(
        WatchRequest request,
        IServerStreamWriter<GradeRecord> responseStream,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId))
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Thieu student_id."));

        var (id, reader) = store.Subscribe(request.StudentId);
        try
        {
            await foreach (var record in reader.ReadAllAsync(context.CancellationToken))
                await responseStream.WriteAsync(record);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            store.Unsubscribe(id);
        }
    }
}
