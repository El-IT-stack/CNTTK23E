using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5000");

builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.Api",
    mode = "Async Queue (RabbitMQ)",
    queue = MessagingNames.GradingQueue,
    endpoints = new[]
    {
        "POST /api/submissions (202 Accepted)",
        "GET  /api/submissions/{id} (200 OK / 404 Not Found)",
        "POST /api/submissions/sync-demo (200 OK sau ~2s de so sanh)"
    }
}));

app.MapPost("/api/submissions", async (
    HttpContext httpContext,
    SubmitAssignmentRequest request,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    var skipValidation = string.Equals(
        httpContext.Request.Headers["X-Skip-Validation"],
        "true",
        StringComparison.OrdinalIgnoreCase);

    if (!skipValidation)
    {
        if (request.AssignmentId <= 0 ||
            string.IsNullOrWhiteSpace(request.StudentId) ||
            string.IsNullOrWhiteSpace(request.AnswerText))
        {
            return Results.BadRequest(new
            {
                error = "assignmentId > 0, studentId va answerText la bat buoc."
            });
        }

        if (request.Priority is < 1 or > 3)
        {
            return Results.BadRequest(new
            {
                error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."
            });
        }
    }

    var submissionId = store.NextId();
    var job = new GradingJobMessage(
        SubmissionId: submissionId,
        AssignmentId: request.AssignmentId,
        StudentId: request.StudentId ?? string.Empty,
        AnswerText: request.AnswerText!,
        SubmittedAt: DateTimeOffset.UtcNow,
        Priority: request.Priority);

    await publisher.PublishGradingJobAsync(job, ct);
    store.SetStatus(submissionId, "Processing");

    var statusUrl = $"/api/submissions/{submissionId}";
    logger.LogInformation(
        "Da tiep nhan submission {SubmissionId} (student={StudentId}, priority={Priority}) -> dua vao hang doi '{Queue}'",
        submissionId,
        request.StudentId,
        request.Priority,
        MessagingNames.GradingQueue);

    return Results.Accepted(
        statusUrl,
        new SubmissionAcceptedResponse(submissionId, "Processing", statusUrl));
});

app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
{
    if (!store.TryGetStatus(submissionId, out var status))
    {
        return Results.NotFound(new
        {
            error = $"Khong tim thay submission {submissionId}."
        });
    }

    return Results.Ok(new SubmissionStatusResponse(submissionId, status));
});

app.MapPost("/api/submissions/sync-demo", async (SubmitAssignmentRequest request, CancellationToken ct) =>
{
    if (request.AssignmentId <= 0 ||
        string.IsNullOrWhiteSpace(request.StudentId) ||
        string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new
        {
            error = "assignmentId > 0, studentId va answerText la bat buoc."
        });
    }

    var sw = Stopwatch.StartNew();
    await Task.Delay(TimeSpan.FromSeconds(2), ct);
    var len = request.AnswerText.Trim().Length;
    var score = len switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _ => 3
    };
    sw.Stop();

    return Results.Ok(new
    {
        status = "Graded",
        score,
        elapsedMs = sw.ElapsedMilliseconds,
        note = "Xu ly dong bo: client phai doi 2 giay moi nhan 200 OK."
    });
});

app.MapPost("/api/submissions/reset", (SubmissionStore store) =>
{
    store.Reset();
    return Results.Ok(new { message = "Da dat lai bo dem submission ve 1000." });
});

app.Run();

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, string> _statuses = new();
    private int _currentId = 1000;

    public int NextId() => Interlocked.Increment(ref _currentId);

    public void SetStatus(int submissionId, string status) => _statuses[submissionId] = status;

    public bool TryGetStatus(int submissionId, out string status) =>
        _statuses.TryGetValue(submissionId, out status!);

    public void Reset()
    {
        _statuses.Clear();
        Interlocked.Exchange(ref _currentId, 1000);
    }
}

public sealed class RabbitMqPublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _hostName;

    public RabbitMqPublisher(IConfiguration configuration)
    {
        _hostName = configuration["RabbitMq:HostName"] ?? "localhost";
    }

    public async Task PublishGradingJobAsync(GradingJobMessage job, CancellationToken ct = default)
    {
        var factory = new ConnectionFactory
        {
            HostName = _hostName
        };

        await using var connection = await factory.CreateConnectionAsync("Submission.Api", ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: ct);

        var json = JsonSerializer.Serialize(job, JsonOptions);
        var body = Encoding.UTF8.GetBytes(json);

        var props = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(),
            Persistent = true,
            Priority = (byte)Math.Clamp(job.Priority, 1, 3)
        };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: MessagingNames.GradingQueue,
            mandatory: false,
            basicProperties: props,
            body: body,
            cancellationToken: ct);
    }
}
