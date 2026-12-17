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
var restApiUrl = args.Length > 1 ? args[1] : "http://localhost:5000";

var answer = "gRPC dung hop dong .proto de tao client stub va server stub.";

Console.WriteLine($"Ket noi truc tiep Grading.GrpcService tai {gradingUrl}");

using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);

try
{
    // ── (1) GỌI gRPC TRỰC TIẾP (UNARY) ───────────────────────────────────────
    Console.WriteLine("\n(1) Goi gRPC GradeSubmission truc tiep");
    var req = new GradeSubmissionRequest
    {
        SubmissionId = 1001,
        AssignmentId = 1,
        StudentId = "SV001",
        AnswerText = answer
    };

    var reply = await grading.GradeSubmissionAsync(req, deadline: DateTime.UtcNow.AddSeconds(3));
    Console.WriteLine($"  SubmissionId={reply.SubmissionId}, Score={reply.Score}, Grader={reply.Grader}");
    Console.WriteLine($"  Feedback={reply.Feedback}");

    // ── (2) SO KÍCH THƯỚC NỘI DUNG JSON VS PROTOBUF (SLIDE 58) ───────────────
    Console.WriteLine("\n(2) So kich thuoc noi dung goi tin (1 yeu cau & 1 phan hoi)");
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
    var pbReqBytes = req.CalculateSize() + 5; // 5 byte khung gRPC + Protobuf
    var jsonReplyBytes = Encoding.UTF8.GetByteCount(jsonReply);
    var pbReplyBytes = reply.CalculateSize() + 5;

    Console.WriteLine($"  Yeu cau : JSON {jsonReqBytes} B | Protobuf {pbReqBytes} B ({100.0 * pbReqBytes / jsonReqBytes:F1}%)");
    Console.WriteLine($"  Phan hoi: JSON {jsonReplyBytes} B | Protobuf {pbReplyBytes} B ({100.0 * pbReplyBytes / jsonReplyBytes:F1}%)");
    Console.WriteLine($"  Tong    : JSON {jsonReqBytes + jsonReplyBytes} B | Protobuf {pbReqBytes + pbReplyBytes} B ({100.0 * (pbReqBytes + pbReplyBytes) / (jsonReqBytes + jsonReplyBytes):F1}%)");
    Console.WriteLine($"  Protobuf (hex): {Convert.ToHexString(req.ToByteArray())}");

    // ── (3) BT2: WATCHSUBMISSIONS (SERVER STREAMING) ─────────────────────────
    Console.WriteLine("\n(3) BT2 - WatchSubmissions(SV001): server streaming");
    using (var watchCts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
    {
        var receivedOnStream = new List<GradeRecord>();
        using var watchCall = grading.WatchSubmissions(
            new WatchRequest { StudentId = "SV001" },
            cancellationToken: watchCts.Token);

        var readTask = Task.Run(async () =>
        {
            try
            {
                await foreach (var r in watchCall.ResponseStream.ReadAllAsync(watchCts.Token))
                {
                    receivedOnStream.Add(r);
                    Console.WriteLine($"  [luong] bai {r.SubmissionId} cua {r.StudentId}: {r.Score} diem luc {r.GradedAt}");
                    if (receivedOnStream.Count >= 2)
                    {
                        watchCts.Cancel();
                    }
                }
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
            {
                // Đã chủ động hủy luồng sau khi nhận đủ sự kiện
            }
        });

        await Task.Delay(250);

        // Chấm 3 bài: 2 bài của SV001 và 1 bài của SV002 (luồng SV001 chỉ được nhận 2 bài của SV001)
        await grading.GradeSubmissionAsync(new GradeSubmissionRequest
        {
            SubmissionId = 1002,
            AssignmentId = 1,
            StudentId = "SV001",
            AnswerText = "Cau tra loi trung binh hon 12 ky tu."
        });

        await grading.GradeSubmissionAsync(new GradeSubmissionRequest
        {
            SubmissionId = 1003,
            AssignmentId = 1,
            StudentId = "SV002",
            AnswerText = answer
        });

        await grading.GradeSubmissionAsync(new GradeSubmissionRequest
        {
            SubmissionId = 1004,
            AssignmentId = 2,
            StudentId = "SV001",
            AnswerText = new string('a', 85)
        });

        await readTask;
        Console.WriteLine($"  => luong nhan {receivedOnStream.Count} su kien (chi bai cua SV001), da huy luong.");
    }

    // ── (4) BT1: GETSUBMISSIONHISTORY (UNARY) ────────────────────────────────
    Console.WriteLine("\n(4) BT1 - GetSubmissionHistory");
    var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
    Console.WriteLine($"  Lich su cua {history.StudentId} ({history.Records.Count} ban ghi):");
    foreach (var r in history.Records)
    {
        Console.WriteLine($"    - bai {r.SubmissionId} (assignment {r.AssignmentId}): {r.Score} diem luc {r.GradedAt}");
    }

    try
    {
        await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"  student_id rong -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
    }

    // ── (5) BT3: SO SÁNH 100 LẦN GỌI REST VS gRPC (ĐO BYTE TRÊN SOCKET) ──────
    await RunBenchmarkAsync(gradingUrl, restApiUrl, answer);
}
catch (RpcException ex)
{
    Console.WriteLine($"Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

static async Task RunBenchmarkAsync(string gradingUrl, string restApiUrl, string answer)
{
    const int iterations = 100;
    Console.WriteLine($"\n(5) BT3 - So sanh {iterations} lan goi cung chuc nang cham diem (SV='BENCH')");

    var restCounter = new ByteCounter();
    using var restHandler = CreateCountingHandler(restCounter);
    using var restHttp = new HttpClient(restHandler) { BaseAddress = new Uri(restApiUrl) };

    var restPayload = new
    {
        submissionId = 9000,
        assignmentId = 1,
        studentId = "BENCH",
        answerText = answer
    };

    try
    {
        // Warm-up REST
        var warmRest = await restHttp.PostAsJsonAsync("/api/grading", restPayload);
        warmRest.EnsureSuccessStatusCode();
        restCounter.Reset();

        var swRest = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            var resp = await restHttp.PostAsJsonAsync("/api/grading", restPayload);
            resp.EnsureSuccessStatusCode();
            _ = await resp.Content.ReadAsByteArrayAsync();
        }
        swRest.Stop();

        var grpcCounter = new ByteCounter();
        using var grpcHandler = CreateCountingHandler(grpcCounter);
        using var benchChannel = GrpcChannel.ForAddress(gradingUrl, new GrpcChannelOptions { HttpHandler = grpcHandler });
        var benchClient = new GradingService.GradingServiceClient(benchChannel);
        var grpcReq = new GradeSubmissionRequest
        {
            SubmissionId = 9000,
            AssignmentId = 1,
            StudentId = "BENCH",
            AnswerText = answer
        };

        // Warm-up gRPC
        await benchClient.GradeSubmissionAsync(grpcReq);
        grpcCounter.Reset();

        var swGrpc = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            await benchClient.GradeSubmissionAsync(grpcReq);
        }
        swGrpc.Stop();

        var restTotal = restCounter.Sent + restCounter.Received;
        var grpcTotal = grpcCounter.Sent + grpcCounter.Received;
        var ratio = restTotal > 0 ? 100.0 * grpcTotal / restTotal : 0.0;

        Console.WriteLine($"  REST {restApiUrl}/api/grading : gui {restCounter.Sent} B, nhan {restCounter.Received} B, tong {restTotal} B | {swRest.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine($"  gRPC {gradingUrl}             : gui {grpcCounter.Sent} B, nhan {grpcCounter.Received} B, tong {grpcTotal} B | {swGrpc.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine($"  gRPC / REST (byte tren socket): {ratio:F1}%");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"  [Bo qua BT3 REST] Khong ket noi duoc {restApiUrl} ({ex.Message}). Hay chay Submission.GrpcApi de do so sanh REST vs gRPC.");
    }
}

static SocketsHttpHandler CreateCountingHandler(ByteCounter counter)
{
    return new SocketsHttpHandler
    {
        ConnectCallback = async (ctx, ct) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            await socket.ConnectAsync(ctx.DnsEndPoint, ct);
            return new CountingStream(new NetworkStream(socket, ownsSocket: true), counter);
        }
    };
}

sealed class ByteCounter
{
    private long _sent;
    private long _received;
    public long Sent => Interlocked.Read(ref _sent);
    public long Received => Interlocked.Read(ref _received);
    public void AddSent(long n) => Interlocked.Add(ref _sent, n);
    public void AddReceived(long n) => Interlocked.Add(ref _received, n);
    public void Reset()
    {
        Interlocked.Exchange(ref _sent, 0);
        Interlocked.Exchange(ref _received, 0);
    }
}

sealed class CountingStream : Stream
{
    private readonly Stream _inner;
    private readonly ByteCounter _counter;

    public CountingStream(Stream inner, ByteCounter counter)
    {
        _inner = inner;
        _counter = counter;
    }

    public override bool CanRead => _inner.CanRead;
    public override bool CanSeek => _inner.CanSeek;
    public override bool CanWrite => _inner.CanWrite;
    public override long Length => _inner.Length;
    public override long Position { get => _inner.Position; set => _inner.Position = value; }
    public override void Flush() => _inner.Flush();
    public override Task FlushAsync(CancellationToken ct) => _inner.FlushAsync(ct);
    public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
    public override void SetLength(long value) => _inner.SetLength(value);

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = _inner.Read(buffer, offset, count);
        if (n > 0) _counter.AddReceived(n);
        return n;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        var n = await _inner.ReadAsync(buffer, ct);
        if (n > 0) _counter.AddReceived(n);
        return n;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        _counter.AddSent(count);
        _inner.Write(buffer, offset, count);
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        _counter.AddSent(buffer.Length);
        await _inner.WriteAsync(buffer, ct);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _inner.Dispose();
        base.Dispose(disposing);
    }
}
