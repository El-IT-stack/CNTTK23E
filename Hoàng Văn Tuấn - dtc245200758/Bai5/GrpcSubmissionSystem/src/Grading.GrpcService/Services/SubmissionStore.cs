using System.Collections.Concurrent;
using System.Threading.Channels;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class SubmissionStore
{
    private readonly object sync = new();
    private readonly List<GradeRecord> records = new();
    private readonly ConcurrentDictionary<Guid, (string StudentId, Channel<GradeRecord> Channel)> subscribers = new();

    public int NextSubmissionId { get; private set; } = 1001;

    public GradeRecord Add(GradeRecord record)
    {
        lock (sync)
        {
            records.Add(record);
        }

        foreach (var subscriber in subscribers.Values)
        {
            if (subscriber.StudentId == record.StudentId)
                _ = subscriber.Channel.Writer.TryWrite(record);
        }

        return record;
    }

    public int ReserveSubmissionId()
    {
        lock (sync)
        {
            return NextSubmissionId++;
        }
    }

    public IReadOnlyList<GradeRecord> History(string studentId)
    {
        lock (sync)
        {
            return records
                .Where(record => record.StudentId == studentId)
                .Select(record => new GradeRecord
                {
                    SubmissionId = record.SubmissionId,
                    AssignmentId = record.AssignmentId,
                    StudentId = record.StudentId,
                    Score = record.Score,
                    Feedback = record.Feedback,
                    GradedAt = record.GradedAt
                })
                .ToArray();
        }
    }

    public (Guid Id, ChannelReader<GradeRecord> Reader) Subscribe(string studentId)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateUnbounded<GradeRecord>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
        subscribers[id] = (studentId, channel);
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        subscribers.TryRemove(id, out var subscriber);
        subscriber.Channel?.Writer.TryComplete();
    }
}
