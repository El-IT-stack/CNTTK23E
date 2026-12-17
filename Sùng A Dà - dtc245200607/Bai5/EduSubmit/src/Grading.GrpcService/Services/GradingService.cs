using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradingService(StudentEventStore<GradeRecord> store, ILogger<GradingService> logger)
    : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request,
        ServerCallContext context)
    {
        if (request.SubmissionId <= 0 || request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "submission_id, assignment_id va student_id la bat buoc."));

        var answer = request.AnswerText.Trim();
        var score = answer.Length switch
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
            StudentId = request.StudentId.Trim(),
            Score = score,
            Feedback = feedback,
            GradedAt = DateTimeOffset.UtcNow.ToString("O")
        };

        store.Add(record);
        logger.LogInformation("[Grading] cham bai {SubmissionId} cua {StudentId}: {Score} diem",
            record.SubmissionId, record.StudentId, score);

        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = record.SubmissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        });
    }

    public override Task<HistoryReply> GetSubmissionHistory(HistoryRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Thieu student_id."));

        var reply = new HistoryReply { StudentId = request.StudentId };
        reply.Records.AddRange(store.GetForStudent(request.StudentId.Trim())
            .OrderBy(record => record.GradedAt));
        return Task.FromResult(reply);
    }

    public override async Task WatchSubmissions(
        WatchSubmissionsRequest request,
        IServerStreamWriter<GradeRecord> responseStream,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.StudentId))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Thieu student_id."));

        using var subscription = store.Subscribe(request.StudentId.Trim());
        try
        {
            await foreach (var record in subscription.Reader.ReadAllAsync(context.CancellationToken))
                await responseStream.WriteAsync(record);
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            logger.LogInformation("WatchSubmissions stream for {StudentId} was cancelled", request.StudentId);
        }
    }
}
