using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);

// Dang ky SubmissionStore va RabbitMqPublisher dang Singleton
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new { service = "Submission.Api", status = "Running" }));

app.MapPost("/api/submissions", async (SubmitAssignmentRequest request,
    SubmissionStore store, RabbitMqPublisher publisher, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId) ||
        string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new { error = "studentId va answerText la bat buoc." });
    }

    if (request.Priority is < 1 or > 3)
    {
        return Results.BadRequest(new { error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)." });
    }

    var submissionId = store.CreateProcessingSubmission();          // 1 cap ma
    var job = new GradingJobMessage(submissionId, request.AssignmentId,
        request.StudentId, request.AnswerText, DateTimeOffset.UtcNow, request.Priority);
    await publisher.PublishAsync(job, ct);                          // 2 gui viec
    return Results.Accepted($"/api/submissions/{submissionId}",     // 3 tra 202
        new SubmissionAcceptedResponse(submissionId, "Processing",
            $"/api/submissions/{submissionId}"));
});

app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.GetStatus(submissionId) is { } st
        ? Results.Ok(new SubmissionStatusResponse(submissionId, st))
        : Results.NotFound());

app.Run("http://localhost:5000");

// --- 2 class ho tro ---

public class SubmissionStore
{
    private int _nextId;
    private readonly ConcurrentDictionary<int, string> _statuses = new();

    public int CreateProcessingSubmission()
    {
        var id = Interlocked.Increment(ref _nextId);
        _statuses[id] = "Processing";
        return id;
    }

    public string? GetStatus(int submissionId) =>
        _statuses.TryGetValue(submissionId, out var status) ? status : null;
}

public class RabbitMqPublisher : IAsyncDisposable
{
    private readonly ConnectionFactory _factory;
    private IConnection? _connection;
    private IChannel? _channel;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public RabbitMqPublisher(IConfiguration configuration)
    {
        _factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMq:Host"] ?? "localhost"
        };
    }

    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct = default)
    {
        await EnsureConnectedAsync(ct);

        var json = JsonSerializer.Serialize(job);
        var body = Encoding.UTF8.GetBytes(json);

        var properties = new BasicProperties
        {
            ContentType = "application/json",
            Persistent = true
        };

        await _channel!.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: MessagingNames.GradingQueue,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: ct);
    }

    private async Task EnsureConnectedAsync(CancellationToken ct)
    {
        if (_channel is { IsOpen: true }) return;

        await _lock.WaitAsync(ct);
        try
        {
            if (_channel is { IsOpen: true }) return;

            _connection = await _factory.CreateConnectionAsync(ct);
            _channel = await _connection.CreateChannelAsync(cancellationToken: ct);

            await _channel.QueueDeclareAsync(
                queue: MessagingNames.GradingQueue,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null,
                cancellationToken: ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null) await _channel.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
        _lock.Dispose();
    }
}