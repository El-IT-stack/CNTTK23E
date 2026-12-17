using System.Threading.Channels;
using EduSubmit.Grpc;
using Grpc.Core;

namespace Grading.GrpcService;

public sealed class GradeStore
{
    private readonly object gate = new();
    private readonly List<GradeRecord> records = [];
    private readonly Dictionary<Guid, Subscription> subscriptions = [];

    public void Add(GradeRecord record)
    {
        lock (gate)
        {
            records.Add(record.Clone());
            foreach (var (id, subscription) in subscriptions.ToArray())
            {
                if (subscription.StudentId != record.StudentId) continue;
                if (subscription.Channel.Writer.TryWrite(record.Clone())) continue;
                subscription.Channel.Writer.TryComplete(new RpcException(new Status(
                    StatusCode.ResourceExhausted, "Client doc qua cham; doc lai lich su.")));
                subscriptions.Remove(id);
            }
        }
    }

    public GradeRecord[] History(string studentId)
    {
        lock (gate)
            return records.Where(x => x.StudentId == studentId).Select(x => x.Clone()).ToArray();
    }

    public (Guid Id, ChannelReader<GradeRecord> Reader) Subscribe(string studentId)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<GradeRecord>(new BoundedChannelOptions(128)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
        lock (gate) subscriptions.Add(id, new Subscription(studentId, channel));
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        lock (gate)
            if (subscriptions.Remove(id, out var subscription))
                subscription.Channel.Writer.TryComplete();
    }

    private sealed record Subscription(string StudentId, Channel<GradeRecord> Channel);
}
