using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradingService(IConfiguration configuration, GradeStore store)
    : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    public override async Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request, ServerCallContext context)
    {
        var reply = GradingLogic.Grade(request);
        var delay = configuration.GetValue<int>("GradingDelayMs");
        if (delay > 0)
            await Task.Delay(delay, context.CancellationToken);
        context.CancellationToken.ThrowIfCancellationRequested();
        if (request.StudentId != "BENCH")
        {
            store.Add(new GradeRecord
            {
                SubmissionId = request.SubmissionId,
                AssignmentId = request.AssignmentId,
                StudentId = request.StudentId,
                Score = reply.Score,
                Feedback = reply.Feedback,
                GradedAt = DateTimeOffset.UtcNow.ToString("O")
            });
            Console.WriteLine($"[Grading] cham bai {request.SubmissionId} cua {request.StudentId}: {reply.Score} diem");
        }
        return reply;
    }

    public override Task<HistoryReply> GetSubmissionHistory(HistoryRequest request, ServerCallContext context)
    {
        var studentId = RequiredStudent(request.StudentId);
        var reply = new HistoryReply { StudentId = studentId };
        reply.Records.AddRange(store.History(studentId));
        return Task.FromResult(reply);
    }

    public override async Task WatchSubmissions(WatchRequest request,
        IServerStreamWriter<GradeRecord> responseStream, ServerCallContext context)
    {
        var studentId = RequiredStudent(request.StudentId);
        var (id, reader) = store.Subscribe(studentId);
        try
        {
            // Headers acknowledge registration; client can submit without a timing guess.
            await context.WriteResponseHeadersAsync(new Metadata { { "watch-ready", "true" } });
            await foreach (var record in reader.ReadAllAsync(context.CancellationToken))
                await responseStream.WriteAsync(record);
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested) { }
        finally { store.Unsubscribe(id); }
    }

    private static string RequiredStudent(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Thieu student_id."));
        return studentId.Trim();
    }
}
