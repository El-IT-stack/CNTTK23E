using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.Services;

public sealed class SubmissionGradingService(GradeStore store, ILogger<SubmissionGradingService> logger)
    : GradingService.GradingServiceBase
{
    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request, ServerCallContext context)
    {
        var score = request.AnswerText.Trim().Length switch
        {
            >= 80 => 10,
            >= 40 => 8,
            >= 12 => 6,
            _ => 3
        };
        var feedback = score >= 8
            ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
            : "Bai nop can bo sung lap luan va vi du cu the hon.";

        store.Save(new GradeRecord
        {
            SubmissionId = request.SubmissionId,
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId,
            Score = score,
            Feedback = feedback,
            GradedAt = DateTimeOffset.UtcNow.ToString("O")
        });
        logger.LogInformation("Cham bai {SubmissionId} cua {StudentId}: {Score} diem",
            request.SubmissionId, request.StudentId, score);

        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        });
    }

    public override Task<HistoryReply> GetSubmissionHistory(HistoryRequest request, ServerCallContext context)
    {
        ValidateStudent(request.StudentId);
        var reply = new HistoryReply { StudentId = request.StudentId };
        reply.Records.AddRange(store.History(request.StudentId));
        return Task.FromResult(reply);
    }

    public override async Task WatchSubmissions(WatchRequest request,
        IServerStreamWriter<GradeRecord> responseStream, ServerCallContext context)
    {
        ValidateStudent(request.StudentId);
        var subscription = store.Subscribe(request.StudentId);
        try
        {
            await context.WriteResponseHeadersAsync(new Metadata());
            await foreach (var record in subscription.Reader.ReadAllAsync(context.CancellationToken))
                await responseStream.WriteAsync(record, context.CancellationToken);
        }
        finally
        {
            store.Unsubscribe(request.StudentId, subscription);
        }
    }

    private static void ValidateStudent(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Thieu student_id."));
    }
}
