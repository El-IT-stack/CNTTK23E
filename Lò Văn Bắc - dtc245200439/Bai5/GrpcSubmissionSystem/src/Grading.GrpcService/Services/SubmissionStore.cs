using System.Collections.Concurrent;
using System.Threading.Channels;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<string, List<GradeRecord>> _historyByStudent = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Guid, (string StudentId, Channel<GradeRecord> Channel)> _subscribers = new();
    private readonly object _historyLock = new();

    public void Record(GradeRecord record)
    {
        lock (_historyLock)
        {
            var list = _historyByStudent.GetOrAdd(record.StudentId, _ => []);
            list.Add(record);
        }

        foreach (var subscriber in _subscribers.Values)
        {
            if (string.Equals(subscriber.StudentId, record.StudentId, StringComparison.Ordinal))
            {
                subscriber.Channel.Writer.TryWrite(record);
            }
        }
    }

    public IReadOnlyList<GradeRecord> History(string studentId)
    {
        lock (_historyLock)
        {
            if (!_historyByStudent.TryGetValue(studentId, out var list))
                return [];

            return list.Select(item => item.Clone()).ToList();
        }
    }

    public (Guid Id, ChannelReader<GradeRecord> Reader) Subscribe(string studentId)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateUnbounded<GradeRecord>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });
        _subscribers[id] = (studentId, channel);
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        if (_subscribers.TryRemove(id, out var subscriber))
        {
            subscriber.Channel.Writer.TryComplete();
        }
    }
}
