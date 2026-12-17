using System.Collections.Concurrent;
using System.Threading.Channels;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class GradingStore
{
    private readonly List<GradeRecord> _records = [];
    private readonly object _lock = new();
    private readonly ConcurrentDictionary<Guid, (string StudentFilter, Channel<GradeRecord> Channel)> _subscribers = new();

    public void Add(GradeRecord record)
    {
        lock (_lock)
        {
            _records.Add(record);
        }

        foreach (var (_, sub) in _subscribers)
        {
            if (string.IsNullOrEmpty(sub.StudentFilter) ||
                string.Equals(sub.StudentFilter, record.StudentId, StringComparison.OrdinalIgnoreCase))
            {
                sub.Channel.Writer.TryWrite(record);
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
        _subscribers[id] = (studentId.Trim(), channel);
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
