using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);

var rabbitMqHostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var submissions = new ConcurrentDictionary<int, SubmissionStatusResponse>();
var sequence = 0;

builder.Services.AddSingleton(submissions);
builder.Services.AddSingleton<IConnection>(_ =>
{
    var factory = new ConnectionFactory { HostName = rabbitMqHostName };
    return factory.CreateConnectionAsync().GetAwaiter().GetResult();
});

var app = builder.Build();

app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    IConnection connection,
    ConcurrentDictionary<int, SubmissionStatusResponse> store) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId) || string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new { error = "studentId va answerText la bat buoc." });
    }

    if (request.Priority is < 1 or > 3)
    {
        return Results.BadRequest(new { error = "priority chi nhan 1..3 (1: thuong, 2: cao, 3: khan)." });
    }

    var submissionId = Interlocked.Increment(ref sequence);
    store[submissionId] = new SubmissionStatusResponse(submissionId, "Processing");

    var job = new GradingJobMessage(
        SubmissionId: submissionId,
        AssignmentId: request.AssignmentId,
        StudentId: request.StudentId,
        AnswerText: request.AnswerText,
        SubmittedAt: DateTimeOffset.UtcNow,
        Priority: request.Priority);

    await using var channel = await connection.CreateChannelAsync();
    await channel.QueueDeclareAsync(
        queue: MessagingNames.GradingQueue,
        durable: true,
        exclusive: false,
        autoDelete: false,
        arguments: null);

    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job));
    var props = new BasicProperties { Persistent = true };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: MessagingNames.GradingQueue,
        mandatory: false,
        basicProperties: props,
        body: body);

    var statusUrl = $"/api/submissions/{submissionId}";
    return Results.Accepted(statusUrl, new SubmissionAcceptedResponse(submissionId, "Processing", statusUrl));
});

app.MapGet("/api/submissions/{id:int}", (int id, ConcurrentDictionary<int, SubmissionStatusResponse> store) =>
    store.TryGetValue(id, out var item) ? Results.Ok(item) : Results.NotFound());

app.Run("http://localhost:5000");