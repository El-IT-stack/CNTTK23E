using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => Results.Text(
    $"Submission.Api (Bai 6) dang chay. POST /api/submissions -> 202 + RabbitMQ '{MessagingNames.GradingQueue}'",
    "text/plain"));

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    CancellationToken ct) =>
{
    // BT1 (Slide 60): kiem tra priority 1..3 ngay tai API bien
    if (request.Priority is < 1 or > 3)
    {
        return Results.BadRequest(new { error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)." });
    }

    if (string.IsNullOrWhiteSpace(request.StudentId))
    {
        return Results.BadRequest(new { error = "studentId la bat buoc." });
    }

    // Luu y PT1 (Slide 59 / README Bai6): ban src/ chua chan thieu answerText de thu nghiem ca PT1
    // (API van tra 202, Grading.Worker gap NullReferenceException truoc ack -> Unacked 1).
    // Ban LoiGiai/Submission.Api da sua loi nay (tra 400 Bad Request theo Slide 61).

    var submissionId = store.CreateProcessingSubmission();
    var job = new GradingJobMessage(
        submissionId,
        request.AssignmentId,
        request.StudentId.Trim(),
        request.AnswerText,
        DateTimeOffset.UtcNow,
        request.Priority);

    await publisher.PublishAsync(job, ct);

    return Results.Accepted(
        $"/api/submissions/{submissionId}",
        new SubmissionAcceptedResponse(
            submissionId,
            "Processing",
            $"/api/submissions/{submissionId}"));
});

app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.GetStatus(submissionId) is { } status
        ? Results.Ok(new SubmissionStatusResponse(submissionId, status))
        : Results.NotFound(new { error = $"Khong tim thay bai nop {submissionId}." }));

// Endpoint doi chieu dong bo (Slide 15 & Slide 67): gia lap cham 2 giay ngay trong request HTTP
app.MapPost("/api/submissions/sync-demo", async (SubmitAssignmentRequest request, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId) ||
        string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new { error = "studentId va answerText la bat buoc." });
    }

    var sw = Stopwatch.StartNew();
    await Task.Delay(TimeSpan.FromSeconds(2), ct);
    sw.Stop();

    var len = request.AnswerText.Trim().Length;
    var score = len switch
    {
        >= 80 => 10,
        >= 40 => 8,
        >= 12 => 6,
        _     => 3
    };

    return Results.Ok(new
    {
        status = "Graded",
        score,
        elapsedMs = sw.ElapsedMilliseconds
    });
});

app.Run();

public sealed class SubmissionStore
{
    private int _nextId = 1000;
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

public sealed class RabbitMqPublisher(IConfiguration configuration)
{
    private readonly string _hostName = configuration["RabbitMq:HostName"] ?? "localhost";

    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct)
    {
        var factory = new ConnectionFactory { HostName = _hostName };
        await using var connection = await factory.CreateConnectionAsync("Submission.Api", ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: ct);

        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job));
        var props = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(),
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
}
