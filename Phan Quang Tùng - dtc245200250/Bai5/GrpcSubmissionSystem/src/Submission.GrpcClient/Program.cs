using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

Console.OutputEncoding = Encoding.UTF8;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
var restApiUrl = args.Length > 1 ? args[1] : "http://localhost:5000";

using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

Console.WriteLine($"(1) Goi truc tiep Grading.GrpcService tai {gradingUrl}");
const string sampleAnswer = "gRPC dung hop dong .proto de tao client stub va server stub.";

var req = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = sampleAnswer
};

var reply = await grading.GradeSubmissionAsync(req, deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"  Ket qua: submissionId={reply.SubmissionId}, score={reply.Score}, grader={reply.Grader}");
Console.WriteLine($"  Nhan xet: {reply.Feedback}");

// Buoc 7: Do kich thuoc JSON vs Protobuf (+ 5 byte khung gRPC)
Console.WriteLine();
Console.WriteLine("(2) So kich thuoc noi dung goi tin (cung 1 bai nop)");
var jsonOpts = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

var reqJsonBytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new
{
    submissionId = req.SubmissionId,
    assignmentId = req.AssignmentId,
    studentId = req.StudentId,
    answerText = req.AnswerText
}, jsonOpts));

var repJsonBytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
}, jsonOpts));

var reqPbBytes = req.CalculateSize() + 5;
var repPbBytes = reply.CalculateSize() + 5;
var reqHex = Convert.ToHexString(req.ToByteArray());

Console.WriteLine($"  Yeu cau  : JSON {reqJsonBytes,3} B | Protobuf {reqPbBytes,3} B ({Math.Round((double)reqPbBytes / reqJsonBytes * 100)}%)");
Console.WriteLine($"  Phan hoi : JSON {repJsonBytes,3} B | Protobuf {repPbBytes,3} B ({Math.Round((double)repPbBytes / repJsonBytes * 100)}%)");
Console.WriteLine($"  Tong     : JSON {reqJsonBytes + repJsonBytes,3} B | Protobuf {reqPbBytes + repPbBytes,3} B ({Math.Round((double)(reqPbBytes + repPbBytes) / (reqJsonBytes + repJsonBytes) * 100)}%)");
Console.WriteLine($"  Protobuf (hex): {reqHex[..Math.Min(36, reqHex.Length)]}...");

// BT2 (Server streaming WatchSubmissions) + BT1 (Unary GetSubmissionHistory)
Console.WriteLine();
Console.WriteLine("(3) BT2 - WatchSubmissions(SV001): server streaming theo doi bai vua cham");
using var watchCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
var receivedStreamCount = 0;

using var watchCall = grading.WatchSubmissions(
    new WatchRequest { StudentId = "SV001" },
    cancellationToken: watchCts.Token);

var watchTask = Task.Run(async () =>
{
    try
    {
        await foreach (var item in watchCall.ResponseStream.ReadAllAsync(watchCts.Token))
        {
            receivedStreamCount++;
            Console.WriteLine($"  [luong] bai {item.SubmissionId} cua {item.StudentId}: {item.Score} diem luc {item.GradedAt}");
            if (receivedStreamCount >= 2)
            {
                watchCts.Cancel();
            }
        }
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
    {
        // Luong duoc dong chu dong sau khi nhan du 2 su kien
    }
    catch (OperationCanceledException)
    {
    }
});

await Task.Delay(150);

// Nop 1 bai ngan cua SV001 (6 diem), 1 bai cua SV002 (8 diem - khong lot vao luong SV001), 1 bai dai cua SV001 (10 diem)
await grading.GradeSubmissionAsync(new GradeSubmissionRequest
{
    SubmissionId = 1002,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = "Cau tra loi ngan vua du 12 ky tu."
});

await grading.GradeSubmissionAsync(new GradeSubmissionRequest
{
    SubmissionId = 1003,
    AssignmentId = 1,
    StudentId = "SV002",
    AnswerText = "Bai cua SV002 co do dai tren 40 ky tu de dat 8 diem nhung khong day vao luong SV001."
});

await grading.GradeSubmissionAsync(new GradeSubmissionRequest
{
    SubmissionId = 1004,
    AssignmentId = 2,
    StudentId = "SV001",
    AnswerText = "Bai nop chi tiet cua SV001 giai thich day du HTTP/2 multiplexing, Protocol Buffers va 4 kieu goi trong gRPC."
});

await watchTask;
Console.WriteLine($"  => Luong nhan {receivedStreamCount} su kien (chi bai cua SV001), da huy luong an toan.");

Console.WriteLine();
Console.WriteLine("(4) BT1 - GetSubmissionHistory(SV001): truy van lich su cham bai");
var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
var summary = string.Join(" | ", history.Records.Select(r => $"bai {r.SubmissionId}: {r.Score} diem"));
Console.WriteLine($"  SV {history.StudentId} ({history.Records.Count} ban ghi): {summary}");

try
{
    await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
}
catch (RpcException ex)
{
    Console.WriteLine($"  Kiem tra student_id rong -> Loi RPC: {ex.StatusCode} ({ex.Status.Detail})");
}

// BT3: So sanh 100 lan goi REST vs gRPC (dem byte that tren Socket bang SocketsHttpHandler.ConnectCallback)
await TryRunSocketBenchmarkAsync(gradingUrl, restApiUrl);

static async Task TryRunSocketBenchmarkAsync(string gradingUrl, string restApiUrl)
{
    try
    {
        using var ping = new HttpClient { Timeout = TimeSpan.FromSeconds(1) };
        var check = await ping.GetAsync(restApiUrl);
        if (!check.IsSuccessStatusCode)
        {
            return;
        }
    }
    catch
    {
        // Submission.GrpcApi (:5000) chua bat -> bo qua phan benchmark REST ma khong bao loi
        return;
    }

    Console.WriteLine();
    Console.WriteLine("(5) BT3 - So sanh 100 lan goi cung chuc nang cham diem (REST vs gRPC)");

    const string benchAnswer = "gRPC dung hop dong .proto de tao client stub va server stub.";

    // Dem byte tren socket cho REST
    var restCounter = new ByteCounter();
    using var restHttp = new HttpClient(CreateCountingHandler(restCounter))
    {
        BaseAddress = new Uri(restApiUrl)
    };

    // Warmup REST
    await restHttp.PostAsJsonAsync("/api/grading", new
    {
        submissionId = 1,
        assignmentId = 1,
        studentId = "BENCH",
        answerText = benchAnswer
    });
    restCounter.Reset();

    var swRest = Stopwatch.StartNew();
    for (var i = 1; i <= 100; i++)
    {
        var r = await restHttp.PostAsJsonAsync("/api/grading", new
        {
            submissionId = i,
            assignmentId = 1,
            studentId = "BENCH",
            answerText = benchAnswer
        });
        _ = await r.Content.ReadAsStringAsync();
    }
    swRest.Stop();

    // Dem byte tren socket cho gRPC
    var grpcCounter = new ByteCounter();
    using var benchChannel = GrpcChannel.ForAddress(gradingUrl, new GrpcChannelOptions
    {
        HttpHandler = CreateCountingHandler(grpcCounter)
    });
    var benchGrpc = new GradingService.GradingServiceClient(benchChannel);

    // Warmup gRPC
    await benchGrpc.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 1,
        AssignmentId = 1,
        StudentId = "BENCH",
        AnswerText = benchAnswer
    });
    grpcCounter.Reset();

    var swGrpc = Stopwatch.StartNew();
    for (var i = 1; i <= 100; i++)
    {
        _ = await benchGrpc.GradeSubmissionAsync(new GradeSubmissionRequest
        {
            SubmissionId = i,
            AssignmentId = 1,
            StudentId = "BENCH",
            AnswerText = benchAnswer
        });
    }
    swGrpc.Stop();

    var ratio = restCounter.Total > 0
        ? Math.Round((double)grpcCounter.Total / restCounter.Total * 100, 1)
        : 0;

    Console.WriteLine($"  REST (100 lan) : gui {restCounter.Sent,6} B, nhan {restCounter.Received,6} B, tong {restCounter.Total,6} B | {swRest.Elapsed.TotalMilliseconds:F1} ms");
    Console.WriteLine($"  gRPC (100 lan) : gui {grpcCounter.Sent,6} B, nhan {grpcCounter.Received,6} B, tong {grpcCounter.Total,6} B | {swGrpc.Elapsed.TotalMilliseconds:F1} ms");
    Console.WriteLine($"  Ti le gRPC / REST tren socket: {ratio}%");
}

static SocketsHttpHandler CreateCountingHandler(ByteCounter counter) => new()
{
    ConnectCallback = async (ctx, ct) =>
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        await socket.ConnectAsync(ctx.DnsEndPoint, ct);
        return new CountingStream(new NetworkStream(socket, ownsSocket: true), counter);
    }
};

sealed class ByteCounter
{
    private long _sent;
    private long _received;
    public long Sent => Interlocked.Read(ref _sent);
    public long Received => Interlocked.Read(ref _received);
    public long Total => Sent + Received;
    public void AddSent(int n) => Interlocked.Add(ref _sent, n);
    public void AddReceived(int n) => Interlocked.Add(ref _received, n);
    public void Reset()
    {
        Interlocked.Exchange(ref _sent, 0);
        Interlocked.Exchange(ref _received, 0);
    }
}

sealed class CountingStream(Stream inner, ByteCounter counter) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set => inner.Position = value; }
    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken ct) => inner.FlushAsync(ct);
    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    public override void SetLength(long value) => inner.SetLength(value);

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = inner.Read(buffer, offset, count);
        if (n > 0) counter.AddReceived(n);
        return n;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        var n = await inner.ReadAsync(buffer, ct);
        if (n > 0) counter.AddReceived(n);
        return n;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        inner.Write(buffer, offset, count);
        counter.AddSent(count);
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        await inner.WriteAsync(buffer, ct);
        counter.AddSent(buffer.Length);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}
