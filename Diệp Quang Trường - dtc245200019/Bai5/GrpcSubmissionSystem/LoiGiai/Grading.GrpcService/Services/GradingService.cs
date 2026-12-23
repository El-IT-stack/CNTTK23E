using System.Collections.Concurrent;
using System.Threading.Channels;
using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService.Services;

public sealed class GradeHistoryStore
{
    private readonly ConcurrentDictionary<string, List<GradeRecord>> _recordsByStudent =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<Guid, Channel<GradeRecord>> _subscribers = new();

    public void Add(GradeRecord record)
    {
        var list = _recordsByStudent.GetOrAdd(record.StudentId, _ => []);
        lock (list)
        {
            list.Add(record);
        }

        foreach (var subscriber in _subscribers.Values)
        {
            subscriber.Writer.TryWrite(record);
        }
    }

    public IReadOnlyList<GradeRecord> GetHistory(string studentId)
    {
        if (!_recordsByStudent.TryGetValue(studentId.Trim(), out var list))
            return [];

        lock (list)
        {
            return list.ToList();
        }
    }

    public (Guid SubscriptionId, ChannelReader<GradeRecord> Reader) Subscribe()
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateUnbounded<GradeRecord>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });
        _subscribers[id] = channel;
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid subscriptionId)
    {
        if (_subscribers.TryRemove(subscriptionId, out var channel))
        {
            channel.Writer.TryComplete();
        }
    }
}

public sealed class GradingServiceImpl : EduSubmit.Grpc.GradingService.GradingServiceBase
{
    private readonly GradeHistoryStore _store;

    public GradingServiceImpl(GradeHistoryStore store)
    {
        _store = store;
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
            _     => 3
        };

        var feedback = score >= 8
            ? "Bai nop co cau tra loi ro rang, du thong tin chinh."
            : "Bai nop can bo sung lap luan va vi du cu the hon.";

        // BT3: khi student_id == "BENCH" thi bo qua luu lich su va log console de benchmark cong bang
        if (!string.Equals(request.StudentId, "BENCH", StringComparison.OrdinalIgnoreCase))
        {
            var record = new GradeRecord
            {
                SubmissionId = request.SubmissionId,
                AssignmentId = request.AssignmentId,
                StudentId = request.StudentId,
                Score = score,
                Feedback = feedback,
                GradedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm:ss")
            };

            _store.Add(record);
            Console.WriteLine($"[Grading] cham bai {request.SubmissionId} cua {request.StudentId}: {score} diem");
        }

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
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Thieu student_id."));

        var reply = new HistoryReply { StudentId = request.StudentId.Trim() };
        reply.Records.AddRange(_store.GetHistory(request.StudentId));
        return Task.FromResult(reply);
    }

    // BT2 (Slide 60): Server streaming theo doi ket qua cham bai realtime theo student_id
    public override async Task WatchSubmissions(
        WatchRequest request,
        IServerStreamWriter<GradeRecord> responseStream,
        ServerCallContext context)
    {
        var filterStudentId = (request.StudentId ?? string.Empty).Trim();
        var (subId, reader) = _store.Subscribe();

        Console.WriteLine(string.IsNullOrEmpty(filterStudentId)
            ? $"[Watch] mo luong theo doi tat ca sinh vien ({subId:N})"
            : $"[Watch] mo luong theo doi sinh vien {filterStudentId} ({subId:N})");

        try
        {
            await foreach (var record in reader.ReadAllAsync(context.CancellationToken))
            {
                if (!string.IsNullOrEmpty(filterStudentId) &&
                    !string.Equals(record.StudentId, filterStudentId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                await responseStream.WriteAsync(record, context.CancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Client huy luong hoac ngat ket noi binh thuong
        }
        finally
        {
            _store.Unsubscribe(subId);
            Console.WriteLine($"[Watch] dong luong ({subId:N})");
        }
    }
}
