using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

builder.Services.AddSingleton<SubmissionRabbitMqPublisher>();

var app = builder.Build();

var nextSubmissionId = StudentInfo.SubmissionIdBase; // 15500 -> bài đầu tiên = 15501
var submissions = new ConcurrentDictionary<int, SubmissionStatusResponse>();

// Ca 1: GET / trả thông tin service và MSSV
app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.Api",
    mssv = StudentInfo.Mssv,
    student = StudentInfo.FullName,
    firstSubmissionId = StudentInfo.SubmissionIdBase + 1,
    queue = MessagingNames.GradingQueue,
    exchange = MessagingNames.SubmissionEventsExchange,
    status = "running"
}));

// Ca 3 & Ca 8: POST /api/submissions -> tạo SubmissionId theo MSSV, đẩy job vào RabbitMQ, trả 202 Processing ngay
app.MapPost("/api/submissions", async (
    HttpRequest httpRequest,
    SubmissionRabbitMqPublisher publisher,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    SubmitAssignmentRequest? request;
    try
    {
        request = await httpRequest.ReadFromJsonAsync<SubmitAssignmentRequest>(cancellationToken: ct);
    }
    catch (JsonException ex)
    {
        return Results.BadRequest(new { error = "INVALID_JSON", message = $"JSON khong hop le: {ex.Message}" });
    }

    if (request is null ||
        request.AssignmentId <= 0 ||
        string.IsNullOrWhiteSpace(request.StudentId) ||
        string.IsNullOrWhiteSpace(request.AnswerText))
    {
        return Results.BadRequest(new
        {
            error = "VALIDATION_ERROR",
            message = "AssignmentId phai > 0, StudentId va AnswerText khong duoc de trong."
        });
    }

    var submissionId = Interlocked.Increment(ref nextSubmissionId);
    var submittedAt = DateTimeOffset.UtcNow;

    var job = new GradingJobMessage(
        SubmissionId: submissionId,
        AssignmentId: request.AssignmentId,
        StudentId: request.StudentId.Trim(),
        AnswerText: request.AnswerText.Trim(),
        SubmittedAt: submittedAt);

    var statusRecord = new SubmissionStatusResponse(
        SubmissionId: submissionId,
        AssignmentId: job.AssignmentId,
        StudentId: job.StudentId,
        Status: "Processing",
        SubmittedAt: submittedAt);

    // Đẩy GradingJobMessage vào hàng đợi durable edusubmit.grading.jobs
    // và phát sự kiện submission.received lên Topic Exchange (BT1 Analytics.Worker)
    // Không gọi trực tiếp Notification.Api!
    await publisher.PublishJobAndReceivedEventAsync(job, ct);

    submissions[submissionId] = statusRecord;

    logger.LogInformation(
        "[Submission.Api-{Mssv}] Tiep nhan bai nop #{Id} (SV={StudentId}, Assignment={AssignmentId}) -> 202 Processing.",
        StudentInfo.Mssv, submissionId, job.StudentId, job.AssignmentId);

    var statusUrl = $"/api/submissions/{submissionId}";
    return Results.Accepted(statusUrl, new SubmissionAcceptedResponse(
        SubmissionId: submissionId,
        Status: "Processing",
        StatusUrl: statusUrl,
        SubmittedAt: submittedAt));
});

// Ca 4 & Ca 7: GET /api/submissions/{submissionId} -> đọc trạng thái (200 Processing hoặc 404)
app.MapGet("/api/submissions/{submissionId:int}", (int submissionId) =>
{
    if (!submissions.TryGetValue(submissionId, out var status))
    {
        return Results.NotFound(new
        {
            error = "SUBMISSION_NOT_FOUND",
            message = $"Khong tim thay bai nop #{submissionId}"
        });
    }

    return Results.Ok(status);
});

app.Run();

sealed class SubmissionRabbitMqPublisher : IAsyncDisposable
{
    private readonly string _hostName;
    private readonly string _userName;
    private readonly string _password;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    private IConnection? _connection;
    private IChannel? _channel;

    public SubmissionRabbitMqPublisher(IConfiguration config)
    {
        _hostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST")
            ?? config["RabbitMq:HostName"]
            ?? "localhost";
        _userName = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "guest";
        _password = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? "guest";
    }

    private async Task<IChannel> EnsureChannelAsync(CancellationToken ct)
    {
        if (_connection is { IsOpen: true } && _channel is { IsOpen: true })
            return _channel;

        await DisposeCurrentAsync();

        var factory = new ConnectionFactory
        {
            HostName = _hostName,
            UserName = _userName,
            Password = _password,
            ClientProvidedName = StudentInfo.ClientName("Submission.Api")
        };

        _connection = await factory.CreateConnectionAsync(ct);
        _channel = await _connection.CreateChannelAsync(cancellationToken: ct);

        // Hàng đợi công việc bền (durable = true, exclusive = false, autoDelete = false)
        await _channel.QueueDeclareAsync(
            queue: MessagingNames.GradingQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: ct);

        // Topic Exchange cho sự kiện bài nộp (BT1: submission.received)
        await _channel.ExchangeDeclareAsync(
            exchange: MessagingNames.SubmissionEventsExchange,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: ct);

        return _channel;
    }

    public async Task PublishJobAndReceivedEventAsync(GradingJobMessage job, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var channel = await EnsureChannelAsync(ct);

            // 1. Gửi GradingJobMessage vào hàng đợi công việc edusubmit.grading.jobs
            var jobBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job, _jsonOptions));
            var jobProps = new BasicProperties
            {
                MessageId = $"job-{StudentInfo.Last4}-{job.SubmissionId}",
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent
            };

            await channel.BasicPublishAsync(
                exchange: string.Empty,
                routingKey: MessagingNames.GradingQueue,
                mandatory: false,
                basicProperties: jobProps,
                body: jobBody,
                cancellationToken: ct);

            // 2. BT1: Phát sự kiện submission.received lên Topic Exchange để Analytics.Worker thống kê
            var receivedEvt = new SubmissionReceivedEvent(
                EventId: StudentInfo.NewEventId("recv"),
                SubmissionId: job.SubmissionId,
                AssignmentId: job.AssignmentId,
                StudentId: job.StudentId,
                SubmittedAt: job.SubmittedAt);

            var evtBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(receivedEvt, _jsonOptions));
            var evtProps = new BasicProperties
            {
                MessageId = receivedEvt.EventId,
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent
            };

            await channel.BasicPublishAsync(
                exchange: MessagingNames.SubmissionEventsExchange,
                routingKey: MessagingNames.SubmissionReceivedRoutingKey,
                mandatory: false,
                basicProperties: evtProps,
                body: evtBody,
                cancellationToken: ct);
        }
        catch
        {
            await DisposeCurrentAsync();
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task DisposeCurrentAsync()
    {
        if (_channel is not null) { try { await _channel.DisposeAsync(); } catch { } _channel = null; }
        if (_connection is not null) { try { await _connection.DisposeAsync(); } catch { } _connection = null; }
    }

    public async ValueTask DisposeAsync()
    {
        await DisposeCurrentAsync();
        _gate.Dispose();
    }
}
