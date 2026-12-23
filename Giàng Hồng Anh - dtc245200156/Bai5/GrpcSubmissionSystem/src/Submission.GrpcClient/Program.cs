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

Console.WriteLine($"(1) Goi truc tiep Grading.GrpcService tai {gradingUrl}");

var answer = "gRPC dung hop dong .proto de tao client stub va server stub."; // 60 ky tu
var req = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = answer
};

var reply = await grading.GradeSubmissionAsync(req, deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"GradeSubmission(1001, SV001) -> Score={reply.Score}, Grader={reply.Grader}");
Console.WriteLine($"Feedback: {reply.Feedback}");

// (2) Do kich thuoc goi tin JSON vs Protobuf
Console.WriteLine("\n(2) So kich thuoc noi dung goi tin (1 yeu cau + 1 phan hoi)");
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

var reqJsonBytes = Encoding.UTF8.GetByteCount(jsonReq);
var reqPbBytes = req.CalculateSize() + 5; // 5 byte khung gRPC (1 byte nen + 4 byte do dai)
var repJsonBytes = Encoding.UTF8.GetByteCount(jsonReply);
var repPbBytes = reply.CalculateSize() + 5;

Console.WriteLine($"Yeu cau : JSON {reqJsonBytes,3} B | Protobuf {reqPbBytes,3} B");
Console.WriteLine($"Phan hoi: JSON {repJsonBytes,3} B | Protobuf {repPbBytes,3} B");
Console.WriteLine($"Tong    : JSON {reqJsonBytes + repJsonBytes,3} B | Protobuf {reqPbBytes + repPbBytes,3} B");
Console.WriteLine($"Protobuf (hex): {Convert.ToHexString(req.ToByteArray())}");

// (3) BT2: Server streaming WatchSubmissions(SV001)
Console.WriteLine("\n(3) BT2 - WatchSubmissions(SV001): server streaming");
using (var watchCts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
{
    using var watchCall = grading.WatchSubmissions(
        new WatchRequest { StudentId = "SV001" },
        cancellationToken: watchCts.Token);

    var watchTask = Task.Run(async () =>
    {
        try
        {
            await foreach (var rec in watchCall.ResponseStream.ReadAllAsync(watchCts.Token))
            {
                Console.WriteLine($"  [luong] bai {rec.SubmissionId} cua {rec.StudentId}: {rec.Score} diem luc {rec.GradedAt}");
            }
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
        {
            // Expected when watchCts cancels after demo completes
        }
    });

    await Task.Delay(200);

    // Cham them 1 bai cho SV002 (khong vao luong SV001) va 1 bai cho SV001 (vao luong)
    await grading.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 1002,
        AssignmentId = 1,
        StudentId = "SV002",
        AnswerText = "Day la bai nop thu nghiem cho sinh vien SV002 co do dai tren 40 ky tu."
    });

    await grading.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 1003,
        AssignmentId = 1,
        StudentId = "SV001",
        AnswerText = "Day la bai nop day du lap luan va vi du cu the cho sinh vien SV001 dat diem toi da muoi diem."
    });

    await Task.Delay(300);
    watchCts.Cancel();
    await watchTask;
    Console.WriteLine("=> Da huy luong WatchSubmissions.");
}

// (4) BT1: GetSubmissionHistory
Console.WriteLine("\n(4) BT1 - GetSubmissionHistory(SV001)");
var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
foreach (var rec in history.Records)
{
    Console.WriteLine($"  - bai {rec.SubmissionId} (BT {rec.AssignmentId}): {rec.Score} diem | {rec.GradedAt}");
}

try
{
    await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"GetSubmissionHistory(\"\") -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// (5) BT3: So sanh 100 lan goi REST (/api/grading) va gRPC (GradeSubmission)
Console.WriteLine($"\n(5) BT3 - So sanh 100 lan goi REST ({apiUrl}/api/grading) vs gRPC ({gradingUrl})");
await RunBenchmarkAsync(apiUrl, gradingUrl, answer);

static async Task RunBenchmarkAsync(string apiUrl, string gradingUrl, string answer)
{
    const int iterations = 100;

    long restSent = 0, restRecv = 0;
    long grpcSent = 0, grpcRecv = 0;

    SocketsHttpHandler CreateCountingHandler(Action<long> onSend, Action<long> onRecv) => new()
    {
        ConnectCallback = async (ctx, ct) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            await socket.ConnectAsync(ctx.DnsEndPoint, ct);
            return new CountingStream(new NetworkStream(socket, ownsSocket: true), onSend, onRecv);
        }
    };

    try
    {
        using var restHandler = CreateCountingHandler(
            n => Interlocked.Add(ref restSent, n),
            n => Interlocked.Add(ref restRecv, n));
        using var restClient = new HttpClient(restHandler) { BaseAddress = new Uri(apiUrl) };

        // Warmup 1 call
        var restPayload = new { assignmentId = 1, studentId = "BENCH", answerText = answer };
        var warmupRes = await restClient.PostAsJsonAsync("/api/grading", restPayload);
        warmupRes.EnsureSuccessStatusCode();

        Interlocked.Exchange(ref restSent, 0);
        Interlocked.Exchange(ref restRecv, 0);

        var swRest = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            using var resp = await restClient.PostAsJsonAsync("/api/grading", restPayload);
            resp.EnsureSuccessStatusCode();
            await resp.Content.ReadAsByteArrayAsync();
        }
        swRest.Stop();

        using var grpcHandler = CreateCountingHandler(
            n => Interlocked.Add(ref grpcSent, n),
            n => Interlocked.Add(ref grpcRecv, n));
        using var grpcChannel = GrpcChannel.ForAddress(gradingUrl, new GrpcChannelOptions { HttpHandler = grpcHandler });
        var benchClient = new GradingService.GradingServiceClient(grpcChannel);
        var grpcPayload = new GradeSubmissionRequest
        {
            SubmissionId = 1001,
            AssignmentId = 1,
            StudentId = "BENCH",
            AnswerText = answer
        };

        // Warmup 1 call
        await benchClient.GradeSubmissionAsync(grpcPayload);

        Interlocked.Exchange(ref grpcSent, 0);
        Interlocked.Exchange(ref grpcRecv, 0);

        var swGrpc = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            await benchClient.GradeSubmissionAsync(grpcPayload);
        }
        swGrpc.Stop();

        var totalRest = restSent + restRecv;
        var totalGrpc = grpcSent + grpcRecv;
        var ratio = totalRest > 0 ? (double)totalGrpc / totalRest * 100.0 : 0;

        Console.WriteLine($"REST {apiUrl}: gui {restSent} B, nhan {restRecv} B, tong {totalRest} B ({swRest.ElapsedMilliseconds} ms)");
        Console.WriteLine($"gRPC {gradingUrl}: gui {grpcSent} B, nhan {grpcRecv} B, tong {totalGrpc} B ({swGrpc.ElapsedMilliseconds} ms)");
        Console.WriteLine($"gRPC / REST (byte): {ratio:F1}%");
    }
    catch (Exception ex) when (ex is HttpRequestException or SocketException)
    {
        Console.WriteLine($"Bo qua benchmark 100 lan do khong ket noi duoc REST API ({apiUrl}): {ex.Message}");
    }
}

sealed class CountingStream(Stream inner, Action<long> onSend, Action<long> onRecv) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => inner.Length;
    public override long Position { get => inner.Position; set => inner.Position = value; }

    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken ct) => inner.FlushAsync(ct);

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = inner.Read(buffer, offset, count);
        if (n > 0) onRecv(n);
        return n;
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
    {
        var n = await inner.ReadAsync(buffer, offset, count, ct);
        if (n > 0) onRecv(n);
        return n;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        var n = await inner.ReadAsync(buffer, ct);
        if (n > 0) onRecv(n);
        return n;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        onSend(count);
        inner.Write(buffer, offset, count);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct)
    {
        onSend(count);
        return inner.WriteAsync(buffer, offset, count, ct);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        onSend(buffer.Length);
        return inner.WriteAsync(buffer, ct);
    }

    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    public override void SetLength(long value) => inner.SetLength(value);

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}
