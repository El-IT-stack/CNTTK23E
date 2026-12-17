using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5101";
var apiUrl = args.Length > 1 ? args[1].TrimEnd('/') : "http://localhost:5000";

var sampleAnswer = "gRPC dung hop dong .proto de tao client stub va server stub.";

using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

// ==============================================================
// 1. Buoc 7: Goi gRPC truc tiep + Do kich thuoc JSON vs Protobuf
// ==============================================================
Console.WriteLine($"=== (1) Goi gRPC truc tiep toi {gradingUrl} ===");
var req = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = sampleAnswer
};

GradeSubmissionReply? reply = null;
try
{
    reply = await grading.GradeSubmissionAsync(req, deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"Ket qua: submissionId={reply.SubmissionId}, score={reply.Score}, grader={reply.Grader}");
    Console.WriteLine($"Feedback: {reply.Feedback}");
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi RPC khi goi Grading.GrpcService: {ex.StatusCode} - {ex.Status.Detail}");
    return;
}

Console.WriteLine();
Console.WriteLine("=== (2) So kich thuoc noi dung goi tin (JSON vs Protobuf) ===");
var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

var reqJson = JsonSerializer.Serialize(new
{
    submissionId = req.SubmissionId,
    assignmentId = req.AssignmentId,
    studentId = req.StudentId,
    answerText = req.AnswerText
}, jsonOptions);
var reqJsonBytes = Encoding.UTF8.GetByteCount(reqJson);
var reqPbPayload = req.CalculateSize();
var reqPbFramed = reqPbPayload + 5; // 5 byte khung gRPC (1 byte nen + 4 byte do dai)

var repJson = JsonSerializer.Serialize(new
{
    submissionId = reply.SubmissionId,
    score = reply.Score,
    feedback = reply.Feedback,
    grader = reply.Grader
}, jsonOptions);
var repJsonBytes = Encoding.UTF8.GetByteCount(repJson);
var repPbPayload = reply.CalculateSize();
var repPbFramed = repPbPayload + 5;

var totalJson = reqJsonBytes + repJsonBytes;
var totalPb = reqPbFramed + repPbFramed;

Console.WriteLine($"Yeu cau  : JSON {reqJsonBytes,3} B | Protobuf {reqPbPayload,2} B + 5 B khung = {reqPbFramed,3} B ({(double)reqPbFramed / reqJsonBytes * 100:F1}%)");
Console.WriteLine($"Phan hoi : JSON {repJsonBytes,3} B | Protobuf {repPbPayload,2} B + 5 B khung = {repPbFramed,3} B ({(double)repPbFramed / repJsonBytes * 100:F1}%)");
Console.WriteLine($"Tong     : JSON {totalJson,3} B | Protobuf {totalPb,3} B ({(double)totalPb / totalJson * 100:F1}%)");
Console.WriteLine($"Protobuf (hex): {Convert.ToHexString(req.ToByteArray())}");

// ==============================================================
// 2. BT2: Server streaming WatchSubmissions(SV001)
// ==============================================================
Console.WriteLine();
Console.WriteLine("=== (3) BT2 - WatchSubmissions(SV001): server streaming ===");
using (var watchCts = new CancellationTokenSource())
{
    var watchedCount = 0;
    using var watchCall = grading.WatchSubmissions(
        new WatchRequest { StudentId = "SV001" },
        cancellationToken: watchCts.Token);

    var readerTask = Task.Run(async () =>
    {
        try
        {
            await foreach (var item in watchCall.ResponseStream.ReadAllAsync(watchCts.Token))
            {
                watchedCount++;
                Console.WriteLine($"  [luong] bai {item.SubmissionId} cua {item.StudentId}: {item.Score} diem luc {item.GradedAt}");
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

    await Task.Delay(150);

    // Cham 1 bai cua SV001 (6 diem), 1 bai cua SV002 (bi loc bo), 1 bai cua SV001 (10 diem)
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
        AnswerText = "gRPC dung hop dong .proto de tao client stub va server stub."
    });

    await grading.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 1004,
        AssignmentId = 2,
        StudentId = "SV001",
        AnswerText = "gRPC dung HTTP/2 de ghep kenh, dung Protocol Buffers nhi phan va tep .proto chung giua cac dich vu noi bo."
    });

    await Task.Delay(250);
    watchCts.Cancel();
    await readerTask;
    Console.WriteLine($"  => luong nhan {watchedCount} su kien (chi bai cua SV001, loc bo SV002), da huy luong.");
}

// ==============================================================
// 3. BT1: GetSubmissionHistory(SV001) va ca loi student_id rong
// ==============================================================
Console.WriteLine();
Console.WriteLine("=== (4) BT1 - GetSubmissionHistory ===");
try
{
    var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
    Console.WriteLine($"Lich su cua {history.StudentId} ({history.Records.Count} bai):");
    foreach (var r in history.Records)
    {
        Console.WriteLine($"  - bai {r.SubmissionId} (BT {r.AssignmentId}): {r.Score} diem | {r.GradedAt}");
    }
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi GetSubmissionHistory(SV001): {ex.StatusCode} - {ex.Status.Detail}");
}

try
{
    await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
}
catch (RpcException ex)
{
    Console.WriteLine($"GetSubmissionHistory(\"\") -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// ==============================================================
// 4. BT3: So sanh 100 lan goi REST (/api/grading) va gRPC (:5101)
// ==============================================================
Console.WriteLine();
Console.WriteLine("=== (5) BT3 - So sanh 100 lan goi cung chuc nang cham diem (SV = BENCH) ===");
const int iterations = 100;

try
{
    var restCounter = new ByteCounter();
    using var restHandler = CreateCountingHandler(restCounter);
    using var restHttp = new HttpClient(restHandler) { BaseAddress = new Uri(apiUrl) };

    var grpcCounter = new ByteCounter();
    using var grpcHandler = CreateCountingHandler(grpcCounter);
    using var grpcBenchChannel = GrpcChannel.ForAddress(gradingUrl, new GrpcChannelOptions { HttpHandler = grpcHandler });
    var grpcBenchClient = new GradingService.GradingServiceClient(grpcBenchChannel);

    var benchRestBody = new
    {
        submissionId = 9001,
        assignmentId = 1,
        studentId = "BENCH",
        answerText = sampleAnswer
    };
    var benchGrpcReq = new GradeSubmissionRequest
    {
        SubmissionId = 9001,
        AssignmentId = 1,
        StudentId = "BENCH",
        AnswerText = sampleAnswer
    };

    // Warm-up 1 lan de ket noi TCP/HTTP2 on dinh
    (await restHttp.PostAsJsonAsync("/api/grading", benchRestBody)).EnsureSuccessStatusCode();
    await grpcBenchClient.GradeSubmissionAsync(benchGrpcReq);
    restCounter.Reset();
    grpcCounter.Reset();

    var restSw = Stopwatch.StartNew();
    for (var i = 0; i < iterations; i++)
    {
        using var resp = await restHttp.PostAsJsonAsync("/api/grading", benchRestBody);
        resp.EnsureSuccessStatusCode();
        _ = await resp.Content.ReadAsStringAsync();
    }
    restSw.Stop();

    var grpcSw = Stopwatch.StartNew();
    for (var i = 0; i < iterations; i++)
    {
        _ = await grpcBenchClient.GradeSubmissionAsync(benchGrpcReq);
    }
    grpcSw.Stop();

    var restTotal = restCounter.Sent + restCounter.Received;
    var grpcTotal = grpcCounter.Sent + grpcCounter.Received;
    var ratio = restTotal > 0 ? (double)grpcTotal / restTotal * 100.0 : 0.0;

    Console.WriteLine($"REST {apiUrl}/api/grading : gui {restCounter.Sent} B, nhan {restCounter.Received} B, tong {restTotal} B | {restSw.Elapsed.TotalMilliseconds:F2} ms");
    Console.WriteLine($"gRPC {gradingUrl}         : gui {grpcCounter.Sent} B, nhan {grpcCounter.Received} B, tong {grpcTotal} B | {grpcSw.Elapsed.TotalMilliseconds:F2} ms");
    Console.WriteLine($"Ty le byte tren socket (gRPC / REST): {ratio:F1}%");
}
catch (Exception ex)
{
    Console.WriteLine($"Bo qua BT3 (can chay ca Submission.GrpcApi tai {apiUrl} va Grading.GrpcService tai {gradingUrl}): {ex.Message}");
}

static SocketsHttpHandler CreateCountingHandler(ByteCounter counter)
{
    return new SocketsHttpHandler
    {
        ConnectCallback = async (context, cancellationToken) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            await socket.ConnectAsync(context.DnsEndPoint, cancellationToken);
            return new CountingStream(new NetworkStream(socket, ownsSocket: true), counter);
        }
    };
}

sealed class ByteCounter
{
    private long sent;
    private long received;
    public long Sent => Interlocked.Read(ref sent);
    public long Received => Interlocked.Read(ref received);
    public void AddSent(int count) => Interlocked.Add(ref sent, count);
    public void AddReceived(int count) => Interlocked.Add(ref received, count);
    public void Reset()
    {
        Interlocked.Exchange(ref sent, 0);
        Interlocked.Exchange(ref received, 0);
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
    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    public override void SetLength(long value) => inner.SetLength(value);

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
        counter.AddSent(count);
        inner.Write(buffer, offset, count);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        counter.AddSent(buffer.Length);
        return inner.WriteAsync(buffer, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}
