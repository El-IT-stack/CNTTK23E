using System.Collections.Concurrent;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.json", optional: true).AddEnvironmentVariables();
builder.WebHost.UseUrls("http://localhost:5000");
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new { service = "Submission.Api", status = "healthy" }));

app.MapPost("/api/submissions", async (HttpRequest httpRequest, SubmissionStore store,
    RabbitMqPublisher publisher, ILogger<Program> logger, CancellationToken cancellationToken) =>
{
    SubmitAssignmentRequest? request;
    try
    {
        request = await JsonSerializer.DeserializeAsync<SubmitAssignmentRequest>(
            httpRequest.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web), cancellationToken);
    }
    catch (JsonException)
    {
        return Results.BadRequest(new { error = "Request body must contain valid JSON." });
    }

    if (request is null)
        return Results.BadRequest(new { error = "Request body is required and must be valid JSON." });

    if (request.AssignmentId <= 0)
        return Results.BadRequest(new { error = "assignmentId must be a positive integer." });
    if (string.IsNullOrWhiteSpace(request.StudentId))
        return Results.BadRequest(new { error = "studentId is required." });
    if (string.IsNullOrWhiteSpace(request.AnswerText))
        return Results.BadRequest(new { error = "answerText is required." });
    if (request.Priority is < 1 or > 3)
        return Results.BadRequest(new { error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)." });

    var id = store.Create();
    var job = new GradingJobMessage(id, request.AssignmentId, request.StudentId,
        request.AnswerText, DateTimeOffset.UtcNow, request.Priority);
    try
    {
        await publisher.PublishAsync(job, cancellationToken);
        var statusUrl = $"/api/submissions/{id}";
        return Results.Accepted(statusUrl, new SubmissionAcceptedResponse(id, "Processing", statusUrl));
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        store.Remove(id);
        logger.LogError(ex, "Could not publish submission {SubmissionId} to RabbitMQ.", id);
        return Results.Problem("Submission could not be queued because RabbitMQ is unavailable.", statusCode: 500);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        store.Remove(id);
        throw;
    }
});

app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.TryGetStatus(submissionId, out var status)
        ? Results.Ok(new SubmissionStatusResponse(submissionId, status))
        : Results.NotFound(new { error = $"Submission {submissionId} was not found." }));

app.Run();

internal sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, string> _statuses = new();
    private int _lastId;

    public int Create()
    {
        var id = Interlocked.Increment(ref _lastId);
        _statuses[id] = "Processing";
        return id;
    }

    public bool TryGetStatus(int id, out string status) => _statuses.TryGetValue(id, out status!);
    public void Remove(int id) => _statuses.TryRemove(id, out _);
}

internal sealed class RabbitMqPublisher(IConfiguration configuration) : IAsyncDisposable
{
    private readonly ConnectionFactory _factory = new()
    {
        HostName = configuration["RabbitMq:HostName"] ?? "localhost",
        Port = int.TryParse(configuration["RabbitMq:Port"], out var port) ? port : 5673,
        UserName = configuration["RabbitMq:UserName"] ?? "guest",
        Password = configuration["RabbitMq:Password"] ?? "guest",
        AutomaticRecoveryEnabled = true
    };

    // A short-lived connection/channel keeps this classroom publisher simple and safe per request.
    // A production service can reuse one long-lived connection and serialize channel access.
    public async Task PublishAsync(GradingJobMessage job, CancellationToken cancellationToken)
    {
        await using var connection = await _factory.CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true, exclusive: false,
            autoDelete: false, arguments: null, cancellationToken: cancellationToken);

        var body = JsonSerializer.SerializeToUtf8Bytes(job);
        var properties = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(),
            DeliveryMode = DeliveryModes.Persistent
        };

        await channel.BasicPublishAsync(string.Empty, MessagingNames.GradingQueue,
            mandatory: false, basicProperties: properties, body: body, cancellationToken: cancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
