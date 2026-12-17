using System.Threading.Channels;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class GradingStore
{
    private sealed record Subscriber(string StudentId, Channel<GradeRecord> Channel);

    private readonly object _lock = new();
    private readonly Dictionary<string, List<GradeRecord>> _historyByStudent = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, Subscriber> _subscribers = new();

    public void Add(GradeRecord record)
    {
        List<Subscriber> matchingSubscribers;
        var storedRecord = record.Clone();

        lock (_lock)
        {
            if (!_historyByStudent.TryGetValue(storedRecord.StudentId, out var list))
            {
                list = [];
                _historyByStudent[storedRecord.StudentId] = list;
            }

            list.Add(storedRecord);
            matchingSubscribers = _subscribers.Values
                .Where(s => string.Equals(s.StudentId, storedRecord.StudentId, StringComparison.Ordinal))
                .ToList();
        }

        foreach (var subscriber in matchingSubscribers)
        {
            subscriber.Channel.Writer.TryWrite(storedRecord.Clone());
        }
    }

    public IReadOnlyList<GradeRecord> History(string studentId)
    {
        lock (_lock)
        {
            if (!_historyByStudent.TryGetValue(studentId, out var list))
            {
                return [];
            }

            return list.Select(r => r.Clone()).ToList();
        }
    }

    public (Guid Id, ChannelReader<GradeRecord> Reader) Subscribe(string studentId)
    {
        var channel = Channel.CreateUnbounded<GradeRecord>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });
        var id = Guid.NewGuid();

        lock (_lock)
        {
            _subscribers[id] = new Subscriber(studentId, channel);
        }

        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        Subscriber? removed;
        lock (_lock)
        {
            _subscribers.Remove(id, out removed);
        }

        removed?.Channel.Writer.TryComplete();
    }
}
