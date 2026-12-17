using System.Threading.Channels;
using EduSubmit.Notifications;

namespace Submission.GrpcApi.Services;

public sealed class NotificationHub
{
    private readonly object _gate = new();
    private readonly Dictionary<string, List<Channel<Notification>>> _subscribers = new(StringComparer.OrdinalIgnoreCase);

    public void Publish(Notification notification)
    {
        lock (_gate)
        {
            if (!_subscribers.TryGetValue(notification.StudentId, out var channels)) return;
            foreach (var channel in channels) channel.Writer.TryWrite(notification);
        }
    }

    public (ChannelReader<Notification> Reader, Action Unsubscribe) Subscribe(string studentId)
    {
        var channel = Channel.CreateUnbounded<Notification>(new UnboundedChannelOptions { SingleReader = true });
        lock (_gate)
        {
            if (!_subscribers.TryGetValue(studentId, out var channels))
            {
                channels = [];
                _subscribers[studentId] = channels;
            }
            channels.Add(channel);
        }

        return (channel.Reader, () =>
        {
            lock (_gate)
            {
                if (_subscribers.TryGetValue(studentId, out var channels))
                {
                    channels.Remove(channel);
                    if (channels.Count == 0) _subscribers.Remove(studentId);
                }
            }
            channel.Writer.TryComplete();
        });
    }
}
