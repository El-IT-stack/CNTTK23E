using System.Collections.Concurrent;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
// Console đủ cho bài thực hành; không phụ thuộc quyền ghi Windows Event Log.
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();
var app = builder.Build();
app.MapGet("/", () => $"Submission.Api (Bai 7) {StudentInfo.Tag} dang chay.");
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request, SubmissionStore store,
    RabbitMqPublisher publisher, CancellationToken cancellationToken) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText))
        return Results.BadRequest(new { error = "Can assignmentId > 0, studentId va answerText." });
    var id = store.NextId();
    var job = new GradingJobMessage(id, request.AssignmentId, request.StudentId, request.AnswerText, DateTimeOffset.UtcNow);
    await publisher.PublishAsync(job, cancellationToken);
    store.Save(id);
    app.Logger.LogInformation("{Tag} Nhan bai {Id}, da day job va phat submission.received", StudentInfo.Tag, id);
    return Results.Accepted($"/api/submissions/{id}", new SubmissionAcceptedResponse(id, "Processing", $"/api/submissions/{id}"));
});
app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.Contains(submissionId) ? Results.Ok(new SubmissionStatusResponse(submissionId, "Processing")) : Results.NotFound());
app.Run();

public sealed class SubmissionStore
{
    private int _next = StudentInfo.SubmissionIdBase;
    private readonly ConcurrentDictionary<int, byte> _items = new();
    public int NextId() => Interlocked.Increment(ref _next);
    public void Save(int id) => _items[id] = 0;
    public bool Contains(int id) => _items.ContainsKey(id);
}

public sealed class RabbitMqPublisher(IConfiguration configuration)
{
    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct)
    {
        var factory = new ConnectionFactory { HostName = configuration["RabbitMq:HostName"] ?? "localhost", ClientProvidedName = $"Submission.Api-{StudentInfo.Mssv}" };
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
        await channel.QueueDeclareAsync(MessagingNames.GradingQueue, true, false, false, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic, true, false, cancellationToken: ct);
        await channel.BasicPublishAsync("", MessagingNames.GradingQueue, true,
            new BasicProperties { ContentType = "application/json", MessageId = job.SubmissionId.ToString(), Persistent = true },
            JsonSerializer.SerializeToUtf8Bytes(job), ct);
        var received = new SubmissionReceivedEvent(job.SubmissionId, job.AssignmentId, job.StudentId, job.SubmittedAt);
        await channel.BasicPublishAsync(MessagingNames.SubmissionEventsExchange, MessagingNames.SubmissionReceivedRoutingKey, false,
            new BasicProperties { ContentType = "application/json", MessageId = $"received:{job.SubmissionId}", Persistent = true },
            JsonSerializer.SerializeToUtf8Bytes(received), ct);
    }
}
