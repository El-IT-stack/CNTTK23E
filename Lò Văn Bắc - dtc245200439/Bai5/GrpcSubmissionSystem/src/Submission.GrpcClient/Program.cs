using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
var apiUrl = args.Length > 1 ? args[1] : "http://localhost:5000";

using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

Console.WriteLine($"Ket noi truc tiep den Grading.GrpcService tai {gradingUrl}");

// 1. Goi gRPC truc tiep (unary)
var sampleAnswer = "gRPC dung hop dong .proto de tao client stub va server stub.";
var req = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = sampleAnswer
};

var reply = await grading.GradeSubmissionAsync(req, deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"\n(1) Ket qua GradeSubmission truc tiep:");
Console.WriteLine($"    SubmissionId={reply.SubmissionId}, Score={reply.Score}, Grader={reply.Grader}");
Console.WriteLine($"    Feedback={reply.Feedback}");

// 2. Do kich thuoc JSON vs Protobuf cho cung mot goi tin
var jsonReq = JsonSerializer.Serialize(new
{
    submissionId = req.SubmissionId,
    assignmentId = req.AssignmentId,
    studentId = req.StudentId,
    answerText = req.AnswerText
});
var jsonReply = JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
});

var jsonReqBytes = Encoding.UTF8.GetByteCount(jsonReq);
var protoReqBytes = req.CalculateSize() + 5; // 5 byte khung gRPC (compressed flag + length)
var jsonReplyBytes = Encoding.UTF8.GetByteCount(jsonReply);
var protoReplyBytes = reply.CalculateSize() + 5;

var totalJson = jsonReqBytes + jsonReplyBytes;
var totalProto = protoReqBytes + protoReplyBytes;

Console.WriteLine("\n(2) So sanh kich thuoc noi dung goi tin:");
Console.WriteLine($"    Yeu cau : JSON {jsonReqBytes} B | Protobuf {protoReqBytes} B ({protoReqBytes * 100.0 / jsonReqBytes:F1}%)");
Console.WriteLine($"    Phan hoi: JSON {jsonReplyBytes} B | Protobuf {protoReplyBytes} B ({protoReplyBytes * 100.0 / jsonReplyBytes:F1}%)");
Console.WriteLine($"    Tong    : JSON {totalJson} B | Protobuf {totalProto} B ({totalProto * 100.0 / totalJson:F1}%)");
Console.WriteLine($"    Protobuf (hex yeu cau): {Convert.ToHexString(req.ToByteArray())}");

// 3. BT2: Server streaming WatchSubmissions
Console.WriteLine("\n(3) BT2 - WatchSubmissions(SV001): server streaming");
using var watchCts = new CancellationTokenSource();
using var watchCall = grading.WatchSubmissions(
    new WatchRequest { StudentId = "SV001" },
    cancellationToken: watchCts.Token);

var streamEvents = new List<GradeRecord>();
var watchTask = Task.Run(async () =>
{
    try
    {
        await foreach (var record in watchCall.ResponseStream.ReadAllAsync(watchCts.Token))
        {
            streamEvents.Add(record);
            Console.WriteLine($"    [luong] bai {record.SubmissionId} cua {record.StudentId}: {record.Score} diem luc {record.GradedAt}");
        }
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
    {
        // Huy luong chu dong
    }
    catch (OperationCanceledException)
    {
    }
});

// Cho dang ky luong san sang roi gui 3 bai (2 bai SV001, 1 bai SV002)
await Task.Delay(150);
await grading.GradeSubmissionAsync(new GradeSubmissionRequest
{
    SubmissionId = 1002,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = "gRPC dung HTTP/2 va Protobuf."
});
await grading.GradeSubmissionAsync(new GradeSubmissionRequest
{
    SubmissionId = 1003,
    AssignmentId = 1,
    StudentId = "SV002",
    AnswerText = "Bai nop cua SV002 khong duoc day vao luong SV001."
});
await grading.GradeSubmissionAsync(new GradeSubmissionRequest
{
    SubmissionId = 1004,
    AssignmentId = 2,
    StudentId = "SV001",
    AnswerText = new string('a', 85)
});

await Task.Delay(200);
watchCts.Cancel();
await watchTask;
Console.WriteLine($"    => luong nhan {streamEvents.Count} su kien (chi bai cua SV001), da huy luong.");

// 4. BT1: GetSubmissionHistory
Console.WriteLine("\n(4) BT1 - GetSubmissionHistory(SV001):");
var historyReply = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
foreach (var rec in historyReply.Records)
{
    Console.WriteLine($"    - bai {rec.SubmissionId} (assignment {rec.AssignmentId}): {rec.Score} diem | {rec.GradedAt}");
}

try
{
    await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
}
catch (RpcException ex)
{
    Console.WriteLine($"    - student_id rong -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// 5. BT3: So sanh 100 lan goi REST vs gRPC (byte tren socket + thoi gian)
Console.WriteLine("\n(5) BT3 - So sanh 100 lan goi cung logic cham diem:");
await RunBenchmarkAsync(gradingUrl, apiUrl, sampleAnswer);

static async Task RunBenchmarkAsync(string gradingUrl, string apiUrl, string answer)
{
    const int iterations = 100;
    var restCounter = new ByteCounter();
    var grpcCounter = new ByteCounter();

    using var restHandler = CreateCountingHandler(restCounter);
    using var restClient = new HttpClient(restHandler) { BaseAddress = new Uri(apiUrl) };

    try
    {
        using var probe = await restClient.GetAsync("/");
        if (!probe.IsSuccessStatusCode)
        {
            Console.WriteLine($"    Bo qua BT3 vi {apiUrl} tra ve {(int)probe.StatusCode}.");
            return;
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"    Bo qua BT3 vi khong ket noi duoc {apiUrl}: {ex.Message}");
        return;
    }

    using var grpcHandler = CreateCountingHandler(grpcCounter);
    using var benchChannel = GrpcChannel.ForAddress(gradingUrl, new GrpcChannelOptions { HttpHandler = grpcHandler });
    var benchGrpcClient = new GradingService.GradingServiceClient(benchChannel);

    var restPayload = new
    {
        submissionId = 9001,
        assignmentId = 1,
        studentId = "BENCH",
        answerText = answer
    };
    var grpcPayload = new GradeSubmissionRequest
    {
        SubmissionId = 9001,
        AssignmentId = 1,
        StudentId = "BENCH",
        AnswerText = answer
    };

    // Warm-up 1 lan de JIT & ket noi on dinh truoc khi do
    await (await restClient.PostAsJsonAsync("/api/grading", restPayload)).Content.ReadAsByteArrayAsync();
    await benchGrpcClient.GradeSubmissionAsync(grpcPayload);

    restCounter.Reset();
    var swRest = Stopwatch.StartNew();
    for (var i = 0; i < iterations; i++)
    {
        using var resp = await restClient.PostAsJsonAsync("/api/grading", restPayload);
        resp.EnsureSuccessStatusCode();
        await resp.Content.ReadAsByteArrayAsync();
    }
    swRest.Stop();

    grpcCounter.Reset();
    var swGrpc = Stopwatch.StartNew();
    for (var i = 0; i < iterations; i++)
    {
        await benchGrpcClient.GradeSubmissionAsync(grpcPayload);
    }
    swGrpc.Stop();

    var restTotal = restCounter.BytesSent + restCounter.BytesReceived;
    var grpcTotal = grpcCounter.BytesSent + grpcCounter.BytesReceived;

    Console.WriteLine($"    REST ({apiUrl}/api/grading): gui {restCounter.BytesSent} B, nhan {restCounter.BytesReceived} B, tong {restTotal} B, thoi gian {swRest.ElapsedMilliseconds} ms");
    Console.WriteLine($"    gRPC ({gradingUrl}): gui {grpcCounter.BytesSent} B, nhan {grpcCounter.BytesReceived} B, tong {grpcTotal} B, thoi gian {swGrpc.ElapsedMilliseconds} ms");
    Console.WriteLine($"    Ti le gRPC / REST (tong byte): {grpcTotal * 100.0 / restTotal:F1}%");
}

static SocketsHttpHandler CreateCountingHandler(ByteCounter counter) => new()
{
    ConnectCallback = async (context, cancellationToken) =>
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(context.DnsEndPoint, cancellationToken);
            var networkStream = new NetworkStream(socket, ownsSocket: true);
            return new CountingStream(networkStream, counter);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
};

file sealed class ByteCounter
{
    private long _sent;
    private long _received;

    public long BytesSent => Interlocked.Read(ref _sent);
    public long BytesReceived => Interlocked.Read(ref _received);

    public void AddSent(int count) => Interlocked.Add(ref _sent, count);
    public void AddReceived(int count) => Interlocked.Add(ref _received, count);

    public void Reset()
    {
        Interlocked.Exchange(ref _sent, 0);
        Interlocked.Exchange(ref _received, 0);
    }
}

file sealed class CountingStream(Stream inner, ByteCounter counter) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set => inner.Position = value; }
    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = inner.Read(buffer, offset, count);
        if (n > 0) counter.AddReceived(n);
        return n;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var n = await inner.ReadAsync(buffer, cancellationToken);
        if (n > 0) counter.AddReceived(n);
        return n;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        inner.Write(buffer, offset, count);
        counter.AddSent(count);
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await inner.WriteAsync(buffer, cancellationToken);
        counter.AddSent(buffer.Length);
    }

    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    public override void SetLength(long value) => inner.SetLength(value);
    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}
