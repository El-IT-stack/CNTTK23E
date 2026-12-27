using System.Collections.Concurrent;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();
var app = builder.Build();
// Opt-in teaching profile: reproduce PT1/PT2 from the lecture, never the default.
var slideFaults = builder.Configuration.GetValue<bool>("Lab:SlideFaults");
app.MapGet("/", () => Results.Ok(new { service = "EduSubmit - Bai 6", studentId = "dtc235200025", studentName = "Hoàng Tiến Anh" }));
app.MapGet("/api/submissions/{id:int}", (int id, SubmissionStore store) =>
    store.Get(id) is { } status ? Results.Ok(status) : Results.NotFound());
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request, SubmissionStore store, RabbitMqPublisher publisher, ILogger<Program> logger, CancellationToken ct) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId) || (!slideFaults && string.IsNullOrWhiteSpace(request.AnswerText)))
        return Results.BadRequest(new { error = "assignmentId phai duong; studentId va answerText la bat buoc." });
    if (request.Priority is < 1 or > 3)
        return Results.BadRequest(new { error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)." });
    var id = store.Create();
    try
    {
        await publisher.PublishAsync(new(id, request.AssignmentId, request.StudentId, request.AnswerText, DateTimeOffset.UtcNow, request.Priority), ct);
    }
    catch (Exception ex) when (!ct.IsCancellationRequested)
    {
        store.Remove(id);
        logger.LogError(ex, "Khong xac nhan duoc viec gui submission {Id}", id);
        if (slideFaults) throw; // PT2: show BrokerUnreachableException and HTTP 500.
        return Results.Problem("Khong xac nhan duoc broker; viec gui co the chua thanh cong.", statusCode: 503);
    }
    return Results.Accepted($"/api/submissions/{id}", new SubmissionAcceptedResponse(id, "Processing", $"/api/submissions/{id}"));
});
app.Run();

public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, SubmissionStatusResponse> _items = new();
    private int _id = 1000;
    public int Create() { var id = Interlocked.Increment(ref _id); _items[id] = new(id, "Processing"); return id; }
    public SubmissionStatusResponse? Get(int id) => _items.GetValueOrDefault(id);
    public void Remove(int id) => _items.TryRemove(id, out _);
}
public sealed class RabbitMqPublisher(IConfiguration configuration)
{
    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        var factory = new ConnectionFactory { HostName = configuration["RabbitMQ:HostName"] ?? "localhost", RequestedConnectionTimeout = TimeSpan.FromSeconds(5) };
        await using var connection = await factory.CreateConnectionAsync(token);
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), token);
        await channel.QueueDeclareAsync(MessagingNames.GradingQueue, true, false, false, cancellationToken: token);
        await channel.BasicPublishAsync(string.Empty, MessagingNames.GradingQueue, true,
            new BasicProperties { Persistent = true, ContentType = "application/json", MessageId = job.SubmissionId.ToString() },
            JsonSerializer.SerializeToUtf8Bytes(job), token);
    }
}
