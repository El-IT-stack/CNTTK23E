using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit Submission.Api",
    mode = "Async Queue (RabbitMQ)",
    queue = MessagingNames.GradingQueue,
    status = "Running",
    endpoints = new[]
    {
        "GET /",
        "POST /api/submissions",
        "GET /api/submissions/{submissionId}",
        "PUT /api/submissions/{submissionId}/result",
        "POST /api/submissions/sync-demo"
    }
}));

// Nop bai bat dong bo: kiem tra du lieu -> day job vao RabbitMQ -> tra 202 Accepted ngay
app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    CancellationToken ct) =>
{
    if (request.AssignmentId <= 0)
    {
        return Results.BadRequest(new { error = "assignmentId phai la so nguyen duong." });
    }

    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.BadRequest(new { error = "studentId khong duoc de trong." });
    }

    if (string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new { error = "answerText khong duoc de trong." });
    }

    // BT1: Validate priority nam trong 1..3
    if (request.Priority < 1 || request.Priority > 3)
    {
        return Results.BadRequest(new
        {
            error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."
        });
    }

    var submissionId = store.NextId();
    var submittedAt = DateTimeOffset.UtcNow;

    var job = new GradingJobMessage(
        SubmissionId: submissionId,
        AssignmentId: request.AssignmentId,
        StudentId: request.StudentId.Trim(),
        AnswerText: request.AnswerText.Trim(),
        SubmittedAt: submittedAt,
        Priority: request.Priority);

    // Day vao RabbitMQ truoc khi xac nhan cho client.
    // Neu RabbitMQ tat, BrokerUnreachableException se duoc nem ra (500) va khong luu ban ghi ao.
    await publisher.PublishAsync(job, ct);

    var statusRecord = new SubmissionStatusResponse(
        SubmissionId: submissionId,
        AssignmentId: job.AssignmentId,
        StudentId: job.StudentId,
        Priority: job.Priority,
        Status: "Processing",
        SubmittedAt: submittedAt);

    store.Save(statusRecord);

    var statusUrl = $"/api/submissions/{submissionId}";
    var response = new SubmissionAcceptedResponse(
        SubmissionId: submissionId,
        Status: "Processing",
        StatusUrl: statusUrl,
        Priority: job.Priority);

    return Results.Accepted(statusUrl, response);
});

// Tra cuu trang thai bai nop
app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
{
    return store.TryGet(submissionId, out var submission)
        ? Results.Ok(submission)
        : Results.NotFound(new { error = $"Khong tim thay bai nop #{submissionId}." });
});

// Endpoint callback tuy chon de Grading.Worker bao ket qua cham diem ve API (khi bat API_BASE_URL)
app.MapPut("/api/submissions/{submissionId:int}/result", (
    int submissionId,
    UpdateSubmissionResultRequest result,
    SubmissionStore store) =>
{
    if (result.Score < 0 || result.Score > 10)
    {
        return Results.BadRequest(new { error = "score phai nam trong khoang 0..10." });
    }

    var updated = store.UpdateGrade(submissionId, result.Score, result.GradedBy);
    return updated is not null
        ? Results.Ok(updated)
        : Results.NotFound(new { error = $"Khong tim thay bai nop #{submissionId}." });
});

// Endpoint mo phong cham dong bo (blocking 2s) de so sanh do tre voi POST /api/submissions (202)
app.MapPost("/api/submissions/sync-demo", async (SubmitAssignmentRequest request, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new { error = "studentId va answerText khong duoc de trong." });
    }

    var sw = System.Diagnostics.Stopwatch.StartNew();
    await Task.Delay(TimeSpan.FromSeconds(2), ct);
    sw.Stop();

    var len = request.AnswerText.Trim().Length;
    var score = len switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _ => 3
    };

    return Results.Ok(new
    {
        mode = "Synchronous (blocking)",
        assignmentId = request.AssignmentId,
        studentId = request.StudentId.Trim(),
        score,
        elapsedMs = sw.ElapsedMilliseconds
    });
});

app.Run();

public sealed class SubmissionStore
{
    private int _sequence = 1000;
    private readonly ConcurrentDictionary<int, SubmissionStatusResponse> _items = new();

    public int NextId() => Interlocked.Increment(ref _sequence);

    public void Save(SubmissionStatusResponse record) => _items[record.SubmissionId] = record;

    public bool TryGet(int id, out SubmissionStatusResponse? record) => _items.TryGetValue(id, out record);

    public SubmissionStatusResponse? UpdateGrade(int id, int score, string gradedBy)
    {
        if (!_items.TryGetValue(id, out var current))
        {
            return null;
        }

        var updated = current with
        {
            Status = "Graded",
            Score = score,
            GradedBy = string.IsNullOrWhiteSpace(gradedBy) ? "W1" : gradedBy.Trim(),
            GradedAt = DateTimeOffset.UtcNow
        };

        _items[id] = updated;
        return updated;
    }
}

public sealed class RabbitMqPublisher : IAsyncDisposable
{
    private readonly ConnectionFactory _factory;
    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private IConnection? _connection;

    public RabbitMqPublisher(IConfiguration configuration)
    {
        var hostName = configuration["RabbitMq:HostName"]
            ?? Environment.GetEnvironmentVariable("RabbitMq__HostName")
            ?? "localhost";

        _factory = new ConnectionFactory
        {
            HostName = hostName,
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
        };
    }

    private async Task<IConnection> GetConnectionAsync(CancellationToken ct)
    {
        if (_connection is { IsOpen: true })
        {
            return _connection;
        }

        await _connectionLock.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true })
            {
                return _connection;
            }

            if (_connection is not null)
            {
                await _connection.DisposeAsync();
            }

            _connection = await _factory.CreateConnectionAsync(ct);
            return _connection;
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    public async Task PublishAsync(GradingJobMessage message, CancellationToken ct)
    {
        var connection = await GetConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: ct);

        var json = JsonSerializer.Serialize(message);
        var body = Encoding.UTF8.GetBytes(json);

        var props = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = message.SubmissionId.ToString(),
            Persistent = true
        };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: MessagingNames.GradingQueue,
            mandatory: false,
            basicProperties: props,
            body: body,
            cancellationToken: ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _connectionLock.Dispose();
    }
}
