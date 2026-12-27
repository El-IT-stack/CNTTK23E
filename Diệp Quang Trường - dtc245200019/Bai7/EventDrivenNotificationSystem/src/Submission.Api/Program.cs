// ===== Bai 7 - PI 7.3: Submission.Api (cong 5200, ma bai nop theo MSSV 1901+) =====
// API van chi biet HANG DOI CONG VIEC (+ phat su kien submission.received cho BT1 Analytics.Worker).
// API KHONG biet Notification.Api hay Analytics.Worker ton tai.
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

app.MapGet("/", () => $"Submission.Api (Bai 7) {StudentInfo.Tag} dang chay.");

// POST: nhan bai -> trang thai Processing -> publish job (+ BT1 event submission.received) -> 202 Accepted
app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    SubmissionStore store,
    RabbitMqPublisher publisher,
    CancellationToken cancellationToken) =>
{
    var submissionId = store.CreateProcessingSubmission();
    var now = DateTimeOffset.UtcNow;

    var job = new GradingJobMessage(
        submissionId,
        request.AssignmentId,
        request.StudentId,
        request.AnswerText,
        now);

    await publisher.PublishJobAndReceivedEventAsync(job, cancellationToken);
    app.Logger.LogInformation("{Tag} Nhan bai {SubmissionId}, da day job vao hang doi + phat submission.received",
        StudentInfo.Tag, submissionId);

    // 202 = "da tiep nhan, ket qua chua co" (khac 200 = "day la ket qua")
    return Results.Accepted(
        $"/api/submissions/{submissionId}",
        new SubmissionAcceptedResponse(
            submissionId,
            "Processing",
            $"/api/submissions/{submissionId}"));
});

// GET: hoi trang thai (van Processing: ket qua cham di theo SU KIEN toi Notification.Api)
app.MapGet("/api/submissions/{submissionId:int}", (
    int submissionId,
    SubmissionStore store) =>
{
    var status = store.GetStatus(submissionId);

    return status is null
        ? Results.NotFound()
        : Results.Ok(new SubmissionStatusResponse(submissionId, status));
});

app.Run();

// Kho trang thai trong bo nho (he thong that: CSDL)
public sealed class SubmissionStore
{
    private int _nextSubmissionId = StudentInfo.SubmissionIdBase; // MSSV ...0019 -> 1901, 1902...
    private readonly ConcurrentDictionary<int, string> _statuses = new();

    public int CreateProcessingSubmission()
    {
        var submissionId = Interlocked.Increment(ref _nextSubmissionId);
        _statuses[submissionId] = "Processing";
        return submissionId;
    }

    public string? GetStatus(int submissionId) =>
        _statuses.GetValueOrDefault(submissionId);
}

public sealed class RabbitMqPublisher(IConfiguration configuration)
{
    private readonly string _hostName = configuration["RabbitMq:HostName"] ?? "localhost";

    public async Task PublishJobAndReceivedEventAsync(
        GradingJobMessage job,
        CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = _hostName,
            ClientProvidedName = $"Submission.Api-{StudentInfo.Mssv}"
        };

        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        // 1) Hang doi CONG VIEC (Bai 6)
        await channel.QueueDeclareAsync(
            queue: MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);

        var jobBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job));
        var jobProps = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(CultureInfo.InvariantCulture),
            Persistent = true
        };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: MessagingNames.GradingQueue,
            mandatory: false,
            basicProperties: jobProps,
            body: jobBody,
            cancellationToken: cancellationToken);

        // 2) BT1: Phat su kien submission.received len exchange edusubmit.submission.events
        await channel.ExchangeDeclareAsync(
            exchange: MessagingNames.SubmissionEventsExchange,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        var receivedEvent = new SubmissionReceivedEvent(
            job.SubmissionId,
            job.AssignmentId,
            job.StudentId,
            job.SubmittedAt);

        var evtBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(receivedEvent));
        var evtProps = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(CultureInfo.InvariantCulture),
            Type = nameof(SubmissionReceivedEvent),
            Persistent = true
        };

        await channel.BasicPublishAsync(
            exchange: MessagingNames.SubmissionEventsExchange,
            routingKey: MessagingNames.SubmissionReceivedRoutingKey,
            mandatory: false,
            basicProperties: evtProps,
            body: evtBody,
            cancellationToken: cancellationToken);
    }
}
