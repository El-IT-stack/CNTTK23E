using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();
var app = builder.Build();
app.Use(async (context, next) =>
{
    try { await next(); }
    catch (Microsoft.AspNetCore.Http.BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status400BadRequest)
    {
        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = "Request body JSON khong hop le." });
    }
});
app.MapGet("/", () => $"Submission.Api (Bai 7) {StudentInfo.Tag} dang chay.");
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request, SubmissionStore store, RabbitMqPublisher publisher, CancellationToken ct) =>
{
    if (request.AssignmentId <= 0 || string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText)) return Results.BadRequest(new { error = "assignmentId, studentId va answerText la bat buoc." });
    var id = store.Create();
    await publisher.PublishAsync(new GradingJobMessage(id, request.AssignmentId, request.StudentId, request.AnswerText, DateTimeOffset.UtcNow), ct);
    app.Logger.LogInformation("{Tag} Nhan bai {Id}, da day job vao hang doi", StudentInfo.Tag, id);
    return Results.Accepted($"/api/submissions/{id}", new SubmissionAcceptedResponse(id, "Processing", $"/api/submissions/{id}"));
});
app.MapGet("/api/submissions/{id:int}", (int id, SubmissionStore store) => store.Get(id) is { } status ? Results.Ok(new SubmissionStatusResponse(id, status)) : Results.NotFound());
app.Run();

public sealed class SubmissionStore
{
    private int _next = StudentInfo.SubmissionIdBase;
    private readonly ConcurrentDictionary<int, string> _items = new();
    public int Create() { var id = Interlocked.Increment(ref _next); _items[id] = "Processing"; return id; }
    public string? Get(int id) => _items.GetValueOrDefault(id);
}

public sealed class RabbitMqPublisher(IConfiguration configuration)
{
    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct)
    {
        var factory = new ConnectionFactory { HostName = configuration["RabbitMq:HostName"] ?? "localhost", ClientProvidedName = $"Submission.Api-{StudentInfo.Mssv}" };
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await channel.QueueDeclareAsync(MessagingNames.GradingQueue, true, false, false, cancellationToken: ct);
        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job));
        var properties = new BasicProperties { ContentType = "application/json", MessageId = job.SubmissionId.ToString(CultureInfo.InvariantCulture), Persistent = true };
        await channel.BasicPublishAsync("", MessagingNames.GradingQueue, false, properties, body, ct);
    }
}
