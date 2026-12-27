using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var rabbitHost = builder.Configuration["RabbitMq:HostName"] ?? "localhost";
var rabbitPort = builder.Configuration.GetValue<int?>("RabbitMq:Port") ?? 5673;
var nextSubmissionId = StudentInfo.SubmissionIdBase;
var submissions = new ConcurrentDictionary<int, SubmissionStatusResponse>();

var factory = new ConnectionFactory
{
    HostName = rabbitHost,
    Port = rabbitPort,
    ClientProvidedName = $"Submission.Api-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
var channelLock = new SemaphoreSlim(1, 1);

await channel.QueueDeclareAsync(
    queue: MessagingNames.GradingQueue,
    durable: true,
    exclusive: false,
    autoDelete: false);

await channel.ExchangeDeclareAsync(
    exchange: MessagingNames.SubmissionEventsExchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false);

app.MapGet("/", () => $"{StudentInfo.Tag} Submission.Api is running (EduSubmit 7.3)");

app.MapPost("/api/submissions", async (SubmitAssignmentRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId) ||
        string.IsNullOrWhiteSpace(request.AssignmentCode) ||
        string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new
        {
            error = "studentId, assignmentCode va answerText khong duoc de trong."
        });
    }

    var submissionId = Interlocked.Increment(ref nextSubmissionId);
    var submittedAt = DateTimeOffset.UtcNow;

    var statusResponse = new SubmissionStatusResponse(
        SubmissionId: submissionId,
        StudentId: request.StudentId.Trim(),
        AssignmentCode: request.AssignmentCode.Trim(),
        Status: "Processing",
        SubmittedAt: submittedAt);

    submissions[submissionId] = statusResponse;

    var job = new GradingJobMessage(
        SubmissionId: submissionId,
        StudentId: statusResponse.StudentId,
        AssignmentCode: statusResponse.AssignmentCode,
        AnswerText: request.AnswerText,
        SubmittedAt: submittedAt);

    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job));
    var props = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = submissionId.ToString(),
        Persistent = true
    };

    var receivedEvent = new SubmissionReceivedEvent(
        SubmissionId: submissionId,
        StudentId: statusResponse.StudentId,
        AssignmentCode: statusResponse.AssignmentCode,
        SubmittedAt: submittedAt);

    var receivedBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(receivedEvent));
    var receivedProps = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = $"RECEIVED-{submissionId}",
        Type = MessagingNames.SubmissionReceivedRoutingKey,
        Persistent = true
    };

    await channelLock.WaitAsync();
    try
    {
        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: MessagingNames.GradingQueue,
            mandatory: false,
            basicProperties: props,
            body: body);

        await channel.BasicPublishAsync(
            exchange: MessagingNames.SubmissionEventsExchange,
            routingKey: MessagingNames.SubmissionReceivedRoutingKey,
            mandatory: false,
            basicProperties: receivedProps,
            body: receivedBody);
    }
    finally
    {
        channelLock.Release();
    }

    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Nhan bai #{submissionId} ({statusResponse.AssignmentCode}) -> gui vao {MessagingNames.GradingQueue} & phat {MessagingNames.SubmissionReceivedRoutingKey}");

    var accepted = new SubmissionAcceptedResponse(
        SubmissionId: submissionId,
        Status: "Processing",
        Message: "Bai nop da duoc tiep nhan va dua vao hang doi cham diem.",
        SubmittedAt: submittedAt);

    return Results.Accepted($"/api/submissions/{submissionId}", accepted);
});

app.MapGet("/api/submissions/{submissionId:int}", (int submissionId) =>
    submissions.TryGetValue(submissionId, out var status)
        ? Results.Ok(status)
        : Results.NotFound(new { error = $"Khong tim thay bai nop #{submissionId}" }));

app.Run();
