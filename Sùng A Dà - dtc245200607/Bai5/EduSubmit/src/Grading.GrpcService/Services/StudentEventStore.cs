using System.Threading.Channels;

namespace Grading.GrpcService.Services;

public sealed class StudentEventStore<T> where T : class
{
    private readonly object _gate = new();
    private readonly Func<T, string> _studentId;
    private readonly List<T> _items = [];
    private readonly List<(string StudentId, Channel<T> Channel)> _subscribers = [];

    public StudentEventStore(Func<T, string> studentId) => _studentId = studentId;

    public void Add(T item)
    {
        lock (_gate)
        {
            _items.Add(item);
            foreach (var subscriber in _subscribers.Where(x => x.StudentId == _studentId(item)))
                subscriber.Channel.Writer.TryWrite(item);
        }
    }

    public IReadOnlyList<T> GetForStudent(string studentId)
    {
        lock (_gate)
            return _items.Where(x => _studentId(x) == studentId).ToArray();
    }

    public Subscription Subscribe(string studentId)
    {
        var channel = Channel.CreateUnbounded<T>(new UnboundedChannelOptions { SingleReader = true });
        var registration = (studentId, channel);
        lock (_gate)
            _subscribers.Add(registration);

        return new Subscription(channel.Reader, () =>
        {
            lock (_gate)
            {
                _subscribers.Remove(registration);
                channel.Writer.TryComplete();
            }
        });
    }

    public sealed class Subscription(ChannelReader<T> reader, Action dispose) : IDisposable
    {
        public ChannelReader<T> Reader { get; } = reader;
        public void Dispose() => dispose();
    }
}
