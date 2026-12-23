using System.Collections.Concurrent;
using System.Threading.Channels;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class GradeStore
{
    private readonly object _lock = new();
    private readonly List<GradeRecord> _records = [];
    private readonly ConcurrentDictionary<Guid, (string StudentId, Channel<GradeRecord> Channel)> _subscribers = new();
    private int _nextId = 1000;

    public int NextSubmissionId() => Interlocked.Increment(ref _nextId);

    public void Add(GradeRecord record)
    {
        lock (_lock)
        {
            _records.Add(record);
        }

        foreach (var (_, subscriber) in _subscribers)
        {
            if (string.Equals(subscriber.StudentId, record.StudentId, StringComparison.OrdinalIgnoreCase))
            {
                subscriber.Channel.Writer.TryWrite(record);
            }
        }
    }

    public IReadOnlyList<GradeRecord> History(string studentId)
    {
        lock (_lock)
        {
            return _records
                .Where(r => string.Equals(r.StudentId, studentId, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }

    public (Guid Id, ChannelReader<GradeRecord> Reader) Subscribe(string studentId)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateUnbounded<GradeRecord>();
        _subscribers[id] = (studentId, channel);
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        if (_subscribers.TryRemove(id, out var sub))
        {
            sub.Channel.Writer.TryComplete();
        }
    }
}
