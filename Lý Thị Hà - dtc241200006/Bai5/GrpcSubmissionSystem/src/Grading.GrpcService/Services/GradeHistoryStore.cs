using System.Collections.Concurrent;
using System.Threading.Channels;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class GradeHistoryStore
{
    private readonly List<GradeRecord> records = [];
    private readonly object syncLock = new();
    private readonly ConcurrentDictionary<Guid, (string StudentId, Channel<GradeRecord> Channel)> subscribers = new();

    public void AddAndPublish(GradeRecord record)
    {
        lock (syncLock)
        {
            records.Add(record);
        }

        foreach (var (_, (studentFilter, channel)) in subscribers)
        {
            if (string.IsNullOrWhiteSpace(studentFilter) ||
                string.Equals(studentFilter, record.StudentId, StringComparison.OrdinalIgnoreCase))
            {
                channel.Writer.TryWrite(record.Clone());
            }
        }
    }

    public IReadOnlyList<GradeRecord> History(string studentId)
    {
        lock (syncLock)
        {
            return records
                .Where(r => string.Equals(r.StudentId, studentId, StringComparison.OrdinalIgnoreCase))
                .Select(r => r.Clone())
                .ToList();
        }
    }

    public (Guid Id, ChannelReader<GradeRecord> Reader) Subscribe(string studentId)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateUnbounded<GradeRecord>();
        subscribers[id] = (studentId ?? string.Empty, channel);
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        if (subscribers.TryRemove(id, out var entry))
        {
            entry.Channel.Writer.TryComplete();
        }
    }
}
