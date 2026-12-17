using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";
var apiUrl = args.Length > 1 ? args[1] : "http://localhost:5000";

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

// 1. Ket noi truc tiep toi Grading.GrpcService
using var channel = GrpcChannel.ForAddress(gradingUrl);
var gradingClient = new GradingService.GradingServiceClient(channel);

Console.WriteLine($"=== (1) Goi truc tiep Grading.GrpcService tai {gradingUrl} ===");
var sampleAnswer = "gRPC dung hop dong .proto de tao client stub va server stub.";
var req = new GradeSubmissionRequest
{
    SubmissionId = 1001,
    AssignmentId = 1,
    StudentId = "SV001",
    AnswerText = sampleAnswer
};
var reply = await gradingClient.GradeSubmissionAsync(req, deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"GradeSubmission(1001, SV001) -> score={reply.Score}, grader={reply.Grader}");
Console.WriteLine($"  feedback: {reply.Feedback}");

var longAnswer = "gRPC dung HTTP/2 va Protocol Buffers de toi uu giao tiep giua cac dich vu noi bo voi kieu du lieu chat che.";
var reply2 = await gradingClient.GradeSubmissionAsync(
    new GradeSubmissionRequest
    {
        SubmissionId = 1003,
        AssignmentId = 1,
        StudentId = "SV001",
        AnswerText = longAnswer
    },
    deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine($"GradeSubmission(1003, SV001) -> score={reply2.Score}, grader={reply2.Grader}");

// 2. So sanh kich thuoc payload JSON vs Protobuf
Console.WriteLine();
Console.WriteLine("=== (2) So kich thuoc noi dung goi tin (JSON vs Protobuf) ===");
var jsonReqBytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(
    new
    {
        submissionId = req.SubmissionId,
        assignmentId = req.AssignmentId,
        studentId = req.StudentId,
        answerText = req.AnswerText
    },
    jsonOptions));
var pbReqBytes = req.CalculateSize() + 5; // 5 byte khung gRPC (1 byte nen + 4 byte do dai)

var jsonReplyBytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(
    new
    {
        submissionId = reply.SubmissionId,
        score = reply.Score,
        feedback = reply.Feedback,
        grader = reply.Grader
    },
    jsonOptions));
var pbReplyBytes = reply.CalculateSize() + 5;

Console.WriteLine($"Yeu cau : JSON {jsonReqBytes} B | Protobuf {pbReqBytes} B (tiet kiem {100.0 * (jsonReqBytes - pbReqBytes) / jsonReqBytes:F1}%)");
Console.WriteLine($"Phan hoi: JSON {jsonReplyBytes} B | Protobuf {pbReplyBytes} B (tiet kiem {100.0 * (jsonReplyBytes - pbReplyBytes) / jsonReplyBytes:F1}%)");
Console.WriteLine($"Tong    : JSON {jsonReqBytes + jsonReplyBytes} B | Protobuf {pbReqBytes + pbReplyBytes} B");
Console.WriteLine($"Protobuf req (hex): {Convert.ToHexString(req.ToByteArray())}");

// 3. BT1: GetSubmissionHistory
Console.WriteLine();
Console.WriteLine("=== (3) BT1 - GetSubmissionHistory ===");
var history = await gradingClient.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
Console.WriteLine($"Lich su cua {history.StudentId}: {history.Records.Count} bai");
foreach (var rec in history.Records)
{
    Console.WriteLine($"  - bai {rec.SubmissionId}: {rec.Score} diem luc {rec.GradedAt}");
}

try
{
    await gradingClient.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"student_id rong -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// 4. BT2: WatchSubmissions (server streaming)
Console.WriteLine();
Console.WriteLine("=== (4) BT2 - WatchSubmissions (SV_WATCH) ===");
using (var watchCts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
{
    using var watchCall = gradingClient.WatchSubmissions(
        new WatchRequest { StudentId = "SV_WATCH" },
        cancellationToken: watchCts.Token);

    var streamedEvents = new List<GradeRecord>();
    var readerTask = Task.Run(async () =>
    {
        try
        {
            await foreach (var item in watchCall.ResponseStream.ReadAllAsync(watchCts.Token))
            {
                streamedEvents.Add(item);
                Console.WriteLine($"  [luong] bai {item.SubmissionId} cua {item.StudentId}: {item.Score} diem luc {item.GradedAt}");
                if (streamedEvents.Count >= 2)
                {
                    watchCts.Cancel();
                }
            }
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
        {
        }
        catch (OperationCanceledException)
        {
        }
    });

    await Task.Delay(200);
    await gradingClient.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 2001,
        AssignmentId = 1,
        StudentId = "SV_WATCH",
        AnswerText = "Cau tra loi ngan cho bai 2001."
    });
    await gradingClient.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 2002,
        AssignmentId = 1,
        StudentId = "SV002",
        AnswerText = "Bai cua SV002 khong duoc day vao luong SV_WATCH."
    });
    await gradingClient.GradeSubmissionAsync(new GradeSubmissionRequest
    {
        SubmissionId = 2003,
        AssignmentId = 1,
        StudentId = "SV_WATCH",
        AnswerText = longAnswer
    });

    await readerTask;
    Console.WriteLine($"=> luong nhan {streamedEvents.Count} su kien (chi bai cua SV_WATCH), da huy luong.");
}

// 5. BT3: So sanh 100 lan goi REST (/api/grading) va gRPC (GradeSubmission)
Console.WriteLine();
Console.WriteLine("=== (5) BT3 - So sanh 100 lan goi REST va gRPC (StudentId=BENCH) ===");
try
{
    const int iterations = 100;
    var restCounter = new ByteCounter();
    var grpcCounter = new ByteCounter();

    using var restHandler = CreateCountingHandler(restCounter);
    using var restHttp = new HttpClient(restHandler) { BaseAddress = new Uri(apiUrl) };

    using var grpcHandler = CreateCountingHandler(grpcCounter);
    using var measuredGrpcChannel = GrpcChannel.ForAddress(gradingUrl, new GrpcChannelOptions { HttpHandler = grpcHandler });
    var measuredGrpcClient = new GradingService.GradingServiceClient(measuredGrpcChannel);

    var benchRestPayload = new
    {
        submissionId = 9001,
        assignmentId = 1,
        studentId = "BENCH",
        answerText = sampleAnswer
    };
    var benchGrpcRequest = new GradeSubmissionRequest
    {
        SubmissionId = 9001,
        AssignmentId = 1,
        StudentId = "BENCH",
        AnswerText = sampleAnswer
    };

    // Warm-up 1 lan cho ca hai phia de loai bo chi phi thiet lap ket noi ban dau
    var warmRest = await restHttp.PostAsync(
        "/api/grading",
        new StringContent(JsonSerializer.Serialize(benchRestPayload, jsonOptions), Encoding.UTF8, "application/json"));
    warmRest.EnsureSuccessStatusCode();
    await measuredGrpcClient.GradeSubmissionAsync(benchGrpcRequest);

    restCounter.Reset();
    var restWatch = Stopwatch.StartNew();
    for (var i = 0; i < iterations; i++)
    {
        using var content = new StringContent(
            JsonSerializer.Serialize(benchRestPayload, jsonOptions),
            Encoding.UTF8,
            "application/json");
        using var resp = await restHttp.PostAsync("/api/grading", content);
        resp.EnsureSuccessStatusCode();
        _ = await resp.Content.ReadAsByteArrayAsync();
    }
    restWatch.Stop();

    grpcCounter.Reset();
    var grpcWatch = Stopwatch.StartNew();
    for (var i = 0; i < iterations; i++)
    {
        _ = await measuredGrpcClient.GradeSubmissionAsync(benchGrpcRequest);
    }
    grpcWatch.Stop();

    var restTotal = restCounter.BytesSent + restCounter.BytesReceived;
    var grpcTotal = grpcCounter.BytesSent + grpcCounter.BytesReceived;
    var ratio = restTotal > 0 ? 100.0 * grpcTotal / restTotal : 0;

    Console.WriteLine($"REST ({apiUrl}/api/grading) : gui {restCounter.BytesSent} B, nhan {restCounter.BytesReceived} B, tong {restTotal} B, thoi gian {restWatch.ElapsedMilliseconds} ms");
    Console.WriteLine($"gRPC ({gradingUrl})            : gui {grpcCounter.BytesSent} B, nhan {grpcCounter.BytesReceived} B, tong {grpcTotal} B, thoi gian {grpcWatch.ElapsedMilliseconds} ms");
    Console.WriteLine($"gRPC / REST (byte)             : {ratio:F1}%");
}
catch (Exception ex) when (ex is HttpRequestException || ex is SocketException)
{
    Console.WriteLine($"Bo qua phan do REST vi khong ket noi duoc {apiUrl}: {ex.Message}");
}

static SocketsHttpHandler CreateCountingHandler(ByteCounter counter)
{
    return new SocketsHttpHandler
    {
        ConnectCallback = async (context, cancellationToken) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(context.DnsEndPoint, cancellationToken);
                return new CountingStream(new NetworkStream(socket, ownsSocket: true), counter);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    };
}

internal sealed class ByteCounter
{
    private long _sent;
    private long _received;

    public long BytesSent => Interlocked.Read(ref _sent);
    public long BytesReceived => Interlocked.Read(ref _received);

    public void AddSent(long bytes) => Interlocked.Add(ref _sent, bytes);
    public void AddReceived(long bytes) => Interlocked.Add(ref _received, bytes);

    public void Reset()
    {
        Interlocked.Exchange(ref _sent, 0);
        Interlocked.Exchange(ref _received, 0);
    }
}

internal sealed class CountingStream(Stream inner, ByteCounter counter) : Stream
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
        var read = inner.Read(buffer, offset, count);
        if (read > 0) counter.AddReceived(read);
        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await inner.ReadAsync(buffer, cancellationToken);
        if (read > 0) counter.AddReceived(read);
        return read;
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
