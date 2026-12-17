using System.Collections.Concurrent;
using System.Threading.Channels;
using EduSubmit.Grpc;

namespace Grading.GrpcService;

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, GradeRecord> _records = new();
    private readonly object _watchersLock = new();
    private readonly Dictionary<string, List<Channel<GradeRecord>>> _watchers = new(StringComparer.OrdinalIgnoreCase);

    public void Add(GradeRecord record)
    {
        _records[record.SubmissionId] = record;

        lock (_watchersLock)
        {
            if (!_watchers.TryGetValue(record.StudentId, out var channels))
            {
                return;
            }

            foreach (var channel in channels)
            {
                channel.Writer.TryWrite(record);
            }
        }
    }

    public IReadOnlyList<GradeRecord> History(string studentId) => _records.Values
        .Where(record => string.Equals(record.StudentId, studentId, StringComparison.OrdinalIgnoreCase))
        .OrderBy(record => record.SubmissionId)
        .ToArray();

    public (ChannelReader<GradeRecord> Reader, Action Unsubscribe) Subscribe(string studentId)
    {
        var channel = Channel.CreateUnbounded<GradeRecord>(new UnboundedChannelOptions { SingleReader = true });
        lock (_watchersLock)
        {
            if (!_watchers.TryGetValue(studentId, out var channels))
            {
                channels = [];
                _watchers[studentId] = channels;
            }
            channels.Add(channel);
        }

        return (channel.Reader, () =>
        {
            lock (_watchersLock)
            {
                if (_watchers.TryGetValue(studentId, out var channels))
                {
                    channels.Remove(channel);
                    if (channels.Count == 0)
                    {
                        _watchers.Remove(studentId);
                    }
                }
            }
            channel.Writer.TryComplete();
        });
    }
}
