
using System.Collections.Concurrent;
using EduSubmit.Grpc;
using Grpc.Core;
using System.Threading.Channels;

namespace Grading.GrpcService.Services;

public class GradingService : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private static readonly ConcurrentDictionary<string,
    ConcurrentDictionary<Guid, Channel<GradeRecord>>> Subscribers = new();

    // Luu lich su cham bai theo ma sinh vien
    private static readonly ConcurrentDictionary<string, ConcurrentQueue<GradeRecord>> History = new();

    public override Task<GradeSubmissionReply> GradeSubmission(
        GradeSubmissionRequest request,
        ServerCallContext context)
    {
        string answer = request.AnswerText.Trim();

        int score = answer.Length switch
        {
            >= 80 => 10,
            >= 40 => 8,
            >= 12 => 6,
            _ => 3
        };

        string feedback = score >= 8
            ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
            : "Bai nop can bo sung lap luan va vi du cu the hon.";

        Console.WriteLine(
            $"[Grading] cham bai {request.SubmissionId} - sinh vien {request.StudentId} - diem {score}");

        // Tao ban ghi lich su cham bai
        var record = new GradeRecord
        {
            SubmissionId = request.SubmissionId,
            AssignmentId = request.AssignmentId,
            StudentId = request.StudentId,
            Score = score,
            Feedback = feedback,
            GradedAt = DateTime.UtcNow.ToString("O")
        };

        // Luu ban ghi vao lich su cua sinh vien
        var studentHistory = History.GetOrAdd(
            request.StudentId,
            _ => new ConcurrentQueue<GradeRecord>());

        studentHistory.Enqueue(record);
        if (Subscribers.TryGetValue(request.StudentId, out var studentSubscribers))
{
    foreach (var subscriber in studentSubscribers.Values)
    {
        subscriber.Writer.TryWrite(record);
    }
}

        return Task.FromResult(new GradeSubmissionReply
        {
            SubmissionId = request.SubmissionId,
            Score = score,
            Feedback = feedback,
            Grader = "Grading.GrpcService"
        });
    }

    // Lay lich su cham bai theo ma sinh vien
    public override Task<HistoryReply> GetSubmissionHistory(
        HistoryRequest request,
        ServerCallContext context)
    {
        var reply = new HistoryReply
        {
            StudentId = request.StudentId
        };

        if (History.TryGetValue(request.StudentId, out var studentHistory))
        {
            reply.Records.AddRange(studentHistory.ToArray());
        }

        Console.WriteLine(
            $"[Grading] tra cuu lich su cua sinh vien {request.StudentId}: {reply.Records.Count} bai");

        return Task.FromResult(reply);
    }
    public override async Task WatchSubmissions(
    WatchRequest request,
    IServerStreamWriter<GradeRecord> responseStream,
    ServerCallContext context)
{
    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        throw new RpcException(
            new Status(StatusCode.InvalidArgument, "Thieu student_id."));
    }

    var channel = Channel.CreateUnbounded<GradeRecord>();
    var subscriptionId = Guid.NewGuid();

    var studentSubscribers = Subscribers.GetOrAdd(
        request.StudentId,
        _ => new ConcurrentDictionary<Guid, Channel<GradeRecord>>());

    studentSubscribers[subscriptionId] = channel;

    Console.WriteLine($"[Grading] Bat dau theo doi: {request.StudentId}");

    try
    {
        await foreach (var record in channel.Reader.ReadAllAsync(
            context.CancellationToken))
        {
            await responseStream.WriteAsync(record);
        }
    }
    catch (OperationCanceledException)
    {
        // Client da huy theo doi.
    }
    finally
    {
        studentSubscribers.TryRemove(subscriptionId, out _);
        Console.WriteLine($"[Grading] Ket thuc theo doi: {request.StudentId}");
    }
}
}
