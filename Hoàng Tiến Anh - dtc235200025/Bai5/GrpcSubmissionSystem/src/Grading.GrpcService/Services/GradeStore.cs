using System.Threading.Channels;
using EduSubmit.Grpc;

namespace Grading.Services;

public sealed class GradeStore
{
    private readonly object gate = new();
    private readonly Dictionary<string, List<GradeRecord>> history = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<Channel<GradeRecord>>> watchers = new(StringComparer.Ordinal);

    public void Save(GradeRecord record)
    {
        lock (gate)
        {
            if (!history.TryGetValue(record.StudentId, out var records))
                history[record.StudentId] = records = [];

            records.Add(record);

            if (watchers.TryGetValue(record.StudentId, out var subscribers))
            {
                foreach (var subscriber in subscribers)
                    subscriber.Writer.TryWrite(record);
            }
        }
    }

    public GradeRecord[] History(string studentId)
    {
        lock (gate)
            return history.TryGetValue(studentId, out var records) ? records.ToArray() : [];
    }

    public Channel<GradeRecord> Subscribe(string studentId)
    {
        var channel = Channel.CreateUnbounded<GradeRecord>(new UnboundedChannelOptions { SingleReader = true });
        lock (gate)
        {
            if (!watchers.TryGetValue(studentId, out var subscribers))
                watchers[studentId] = subscribers = [];

            subscribers.Add(channel);
        }

        return channel;
    }

    public void Unsubscribe(string studentId, Channel<GradeRecord> channel)
    {
        lock (gate)
        {
            var subscribers = watchers[studentId];
            subscribers.Remove(channel);
            if (subscribers.Count == 0)
                watchers.Remove(studentId);

            channel.Writer.TryComplete();
        }
    }
}
