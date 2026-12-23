using System.Net.Sockets;

namespace Submission.GrpcClient;

public sealed class WireCounter
{
    private long sent, received;
    public long Sent => Interlocked.Read(ref sent);
    public long Received => Interlocked.Read(ref received);
    public void Reset() { Interlocked.Exchange(ref sent, 0); Interlocked.Exchange(ref received, 0); }
    public void Send(int count) => Interlocked.Add(ref sent, count);
    public void Receive(int count) => Interlocked.Add(ref received, count);

    public HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectCallback = async (context, token) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(context.DnsEndPoint, token);
                    return new CountingStream(new NetworkStream(socket, ownsSocket: true), this);
                }
                catch { socket.Dispose(); throw; }
            }
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
    }
}

// Counts application bytes passing through NetworkStream, including HTTP framing.
// TCP/IP headers, retransmissions and TLS are outside this measurement.
sealed class CountingStream(Stream inner, WireCounter counter) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken token) => inner.FlushAsync(token);
    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = inner.Read(buffer, offset, count); counter.Receive(read); return read;
    }
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
    {
        var read = await inner.ReadAsync(buffer, token); counter.Receive(read); return read;
    }
    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
        => await ReadAsync(buffer.AsMemory(offset, count), token);
    public override void Write(byte[] buffer, int offset, int count)
    {
        inner.Write(buffer, offset, count); counter.Send(count);
    }
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
    {
        await inner.WriteAsync(buffer, token); counter.Send(buffer.Length);
    }
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token)
        => WriteAsync(buffer.AsMemory(offset, count), token).AsTask();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    public override async ValueTask DisposeAsync() { await inner.DisposeAsync(); GC.SuppressFinalize(this); }
}
