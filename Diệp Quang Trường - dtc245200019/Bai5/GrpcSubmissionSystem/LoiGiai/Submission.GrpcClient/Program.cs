using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

Console.OutputEncoding = Encoding.UTF8;

var grpcUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
var restUrl = args.Length > 1 ? args[1] : "http://localhost:5102";

using var grpcChannel = GrpcChannel.ForAddress(grpcUrl);
var grading = new GradingService.GradingServiceClient(grpcChannel);

Console.WriteLine("=== LoiGiai BT2: WatchSubmissions (Server Streaming theo student_id) ===");
using var watchCts = new CancellationTokenSource();
using var streamCall = grading.WatchSubmissions(
    new WatchRequest { StudentId = "SV001" },
    cancellationToken: watchCts.Token);

var watchedRecords = new List<GradeRecord>();
var watchTask = Task.Run(async () =>
{
    try
    {
        await foreach (var rec in streamCall.ResponseStream.ReadAllAsync(watchCts.Token))
        {
            watchedRecords.Add(rec);
            Console.WriteLine($"  [Stream nhan SV001] bai={rec.SubmissionId}, BT={rec.AssignmentId}, diem={rec.Score}, luc={rec.GradedAt}");
        }
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
    {
        // Dong luong chu dong
    }
    catch (OperationCanceledException)
    {
    }
});

// Cho subscriber san sang truoc khi gui bai nop
await Task.Delay(200);

var sampleSubmissions = new[]
{
    new GradeSubmissionRequest { SubmissionId = 2001, AssignmentId = 1, StudentId = "SV001", AnswerText = "gRPC su dung HTTP/2 va Protobuf nen rat nhanh va ro rang hop dong." },
    new GradeSubmissionRequest { SubmissionId = 2002, AssignmentId = 1, StudentId = "SV002", AnswerText = "Bai cua SV002 - khong duoc day vao stream dang loc theo SV001." },
    new GradeSubmissionRequest { SubmissionId = 2003, AssignmentId = 2, StudentId = "SV001", AnswerText = "Server streaming dung mot yeu cau duy nhat de server day nhieu ban ghi ve client qua mot luong HTTP/2 lien tuc." }
};

foreach (var req in sampleSubmissions)
{
    var rep = await grading.GradeSubmissionAsync(req);
    Console.WriteLine($"  [Da nop] {req.StudentId} bai {req.SubmissionId} -> {rep.Score} diem");
}

await Task.Delay(300);
watchCts.Cancel();
await watchTask;
Console.WriteLine($"  Tong so su kien SV001 nhan qua stream: {watchedRecords.Count}/2 (da loc bo SV002)");

Console.WriteLine("\n=== LoiGiai BT1: GetSubmissionHistory(\"SV001\") ===");
var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
foreach (var rec in history.Records)
{
    Console.WriteLine($"  - bai={rec.SubmissionId}, BT={rec.AssignmentId}, diem={rec.Score}, feedback={rec.Feedback}");
}

Console.WriteLine("\n=== LoiGiai BT3: Benchmark 100 luot REST vs gRPC (studentId=\"BENCH\") ===");
const int iterations = 100;
var benchAnswer = "gRPC truyen nhi phan Protobuf tren HTTP/2 giup giam kich thuoc goi tin va do tre giua cac service.";

long grpcSent = 0, grpcRecv = 0;
var grpcHandler = new SocketsHttpHandler
{
    ConnectCallback = async (ctx, ct) =>
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        await socket.ConnectAsync(ctx.DnsEndPoint, ct);
        return new ByteCountingStream(
            new NetworkStream(socket, ownsSocket: true),
            bytes => Interlocked.Add(ref grpcRecv, bytes),
            bytes => Interlocked.Add(ref grpcSent, bytes));
    }
};
using var benchGrpcChannel = GrpcChannel.ForAddress(grpcUrl, new GrpcChannelOptions { HttpHandler = grpcHandler });
var benchGrpcClient = new GradingService.GradingServiceClient(benchGrpcChannel);

// Warmup ket noi va JIT
for (int i = 0; i < 5; i++)
{
    await benchGrpcClient.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 9000 + i,
        AssignmentId = 1,
        StudentId = "BENCH",
        AnswerText = benchAnswer
    });
}
Interlocked.Exchange(ref grpcSent, 0);
Interlocked.Exchange(ref grpcRecv, 0);

var swGrpc = Stopwatch.StartNew();
for (int i = 0; i < iterations; i++)
{
    await benchGrpcClient.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 9100 + i,
        AssignmentId = 1,
        StudentId = "BENCH",
        AnswerText = benchAnswer
    });
}
swGrpc.Stop();
var grpcTotalBytes = grpcSent + grpcRecv;
Console.WriteLine($"  gRPC (100 luot): {swGrpc.ElapsedMilliseconds} ms | Gui: {grpcSent} B | Nhan: {grpcRecv} B | Tong socket: {grpcTotalBytes} B");

long restSent = 0, restRecv = 0;
var restHandler = new SocketsHttpHandler
{
    ConnectCallback = async (ctx, ct) =>
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        await socket.ConnectAsync(ctx.DnsEndPoint, ct);
        return new ByteCountingStream(
            new NetworkStream(socket, ownsSocket: true),
            bytes => Interlocked.Add(ref restRecv, bytes),
            bytes => Interlocked.Add(ref restSent, bytes));
    }
};
using var restClient = new HttpClient(restHandler) { BaseAddress = new Uri(restUrl) };

try
{
    for (int i = 0; i < 5; i++)
    {
        using var warmResp = await restClient.PostAsJsonAsync("/api/grading", new
        {
            submissionId = 9000 + i,
            assignmentId = 1,
            studentId = "BENCH",
            answerText = benchAnswer
        });
        warmResp.EnsureSuccessStatusCode();
    }
    Interlocked.Exchange(ref restSent, 0);
    Interlocked.Exchange(ref restRecv, 0);

    var swRest = Stopwatch.StartNew();
    for (int i = 0; i < iterations; i++)
    {
        using var resp = await restClient.PostAsJsonAsync("/api/grading", new
        {
            submissionId = 9100 + i,
            assignmentId = 1,
            studentId = "BENCH",
            answerText = benchAnswer
        });
        resp.EnsureSuccessStatusCode();
        _ = await resp.Content.ReadAsStringAsync();
    }
    swRest.Stop();
    var restTotalBytes = restSent + restRecv;
    var pctSaved = Math.Round((1.0 - (double)grpcTotalBytes / restTotalBytes) * 100, 1);
    Console.WriteLine($"  REST (100 luot): {swRest.ElapsedMilliseconds} ms | Gui: {restSent} B | Nhan: {restRecv} B | Tong socket: {restTotalBytes} B");
    Console.WriteLine($"  Ket luan       : gRPC tiet kiem {pctSaved}% bang thong TCP thuc te (HTTP/2 + Protobuf vs HTTP/1.1 + JSON)");
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"  Bo qua REST benchmark vi {restUrl} chua chay ({ex.Message})");
}

sealed class ByteCountingStream : Stream
{
    private readonly Stream _inner;
    private readonly Action<long> _onRead;
    private readonly Action<long> _onWrite;

    public ByteCountingStream(Stream inner, Action<long> onRead, Action<long> onWrite)
    {
        _inner = inner;
        _onRead = onRead;
        _onWrite = onWrite;
    }

    public override bool CanRead => _inner.CanRead;
    public override bool CanSeek => _inner.CanSeek;
    public override bool CanWrite => _inner.CanWrite;
    public override long Length => _inner.Length;
    public override long Position { get => _inner.Position; set => _inner.Position = value; }
    public override void Flush() => _inner.Flush();
    public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = _inner.Read(buffer, offset, count);
        if (n > 0) _onRead(n);
        return n;
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        var n = await _inner.ReadAsync(buffer, offset, count, cancellationToken);
        if (n > 0) _onRead(n);
        return n;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var n = await _inner.ReadAsync(buffer, cancellationToken);
        if (n > 0) _onRead(n);
        return n;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        _inner.Write(buffer, offset, count);
        _onWrite(count);
    }

    public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        await _inner.WriteAsync(buffer, offset, count, cancellationToken);
        _onWrite(count);
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await _inner.WriteAsync(buffer, cancellationToken);
        _onWrite(buffer.Length);
    }

    public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
    public override void SetLength(long value) => _inner.SetLength(value);

    protected override void Dispose(bool disposing)
    {
        if (disposing) _inner.Dispose();
        base.Dispose(disposing);
    }

    public override ValueTask DisposeAsync() => _inner.DisposeAsync();
}
