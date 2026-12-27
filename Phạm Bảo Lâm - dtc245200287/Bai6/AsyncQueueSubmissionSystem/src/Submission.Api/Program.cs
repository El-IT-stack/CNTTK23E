using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();
var app = builder.Build();

app.MapGet("/", () => Results.Ok(new { service = "Submission.Api", status = "Ready" }));
app.MapPost("/api/submissions", async (SubmitAssignmentRequest? request, SubmissionStore store, RabbitMqPublisher publisher, CancellationToken ct) =>
{
    if (request is null || string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText) || request.AssignmentId <= 0)
        return Results.BadRequest(new { error = "assignmentId, studentId va answerText la bat buoc." });
    if (request.Priority is < 1 or > 3)
        return Results.BadRequest(new { error = "priority chi nhan 1..3." });

    var id = store.Create();
    var job = new GradingJobMessage(id, request.AssignmentId, request.StudentId.Trim(), request.AnswerText.Trim(), DateTimeOffset.UtcNow, request.Priority);
    try
    {
        await publisher.PublishAsync(job, ct);
        return Results.Accepted($"/api/submissions/{id}", new SubmissionAcceptedResponse(id, "Processing", $"/api/submissions/{id}"));
    }
    catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
    {
        store.Remove(id);
        app.Logger.LogError(ex, "Khong the publish submission vao RabbitMQ");
        return Results.Problem(title: "RabbitMQ unavailable", detail: ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});
app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.Get(submissionId) is { } status ? Results.Ok(new SubmissionStatusResponse(submissionId, status)) : Results.NotFound(new { error = "submission not found" }));
app.Run();

public sealed class SubmissionStore
{
    private int _nextId = 1000;
    private readonly ConcurrentDictionary<int, string> _statuses = new();
    public int Create() { var id = Interlocked.Increment(ref _nextId); _statuses[id] = "Processing"; return id; }
    public string? Get(int id) => _statuses.TryGetValue(id, out var status) ? status : null;
    public void Remove(int id) => _statuses.TryRemove(id, out _);
}

public sealed class RabbitMqPublisher(IConfiguration configuration)
{
    private readonly string _host = configuration["RabbitMq:HostName"] ?? "localhost";
    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var token = timeout.Token;
        var factory = new ConnectionFactory { HostName = _host, AutomaticRecoveryEnabled = true, RequestedConnectionTimeout = TimeSpan.FromSeconds(4), HandshakeContinuationTimeout = TimeSpan.FromSeconds(3) };
        await using var connection = await factory.CreateConnectionAsync(token);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: token);
        await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true, exclusive: false, autoDelete: false, arguments: null, cancellationToken: token);
        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job));
        var props = new BasicProperties { ContentType = "application/json", MessageId = job.SubmissionId.ToString(), Persistent = true };
        await channel.BasicPublishAsync(string.Empty, MessagingNames.GradingQueue, false, props, body, token);
    }
}
