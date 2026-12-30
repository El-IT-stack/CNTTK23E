using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();
builder.Services.AddSingleton<NotificationStore>();
builder.Services.AddHostedService<RabbitMqGradedEventSubscriber>();

var app = builder.Build();

app.MapGet("/", (NotificationStore store, IConfiguration config) => Results.Ok(new
{
    service = "Notification.Api",
    mssv = StudentInfo.Mssv,
    exchange = MessagingNames.SubmissionEventsExchange,
    routingKey = MessagingNames.SubmissionGradedRoutingKey,
    queue = MessagingNames.NotificationQueue,
    hub = "/hubs/submissions",
    logFile = config["NotificationLog:FilePath"] ?? "notifications.jsonl",
    totalNotifications = store.TotalCount,
    endpoints = new[]
    {
        "GET /",
        "GET /api/submissions/{submissionId}/notifications",
        "HUB /hubs/submissions (WatchSubmission)"
    }
}));

app.MapGet("/api/submissions/{submissionId:int}/notifications", (
    int submissionId,
    NotificationStore store) =>
{
    var latest = store.GetLatest(submissionId);
    return latest is null
        ? Results.NotFound(new { error = $"Chua co thong bao cham diem cho bai nop #{submissionId}." })
        : Results.Ok(latest);
});

app.MapHub<SubmissionHub>("/hubs/submissions");

app.Run();

sealed class SubmissionHub(ILogger<SubmissionHub> logger) : Hub
{
    public async Task WatchSubmission(int submissionId)
    {
        var groupName = $"submission:{submissionId}";
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        logger.LogInformation("{Tag} SignalR client {ConnectionId} da tham gia group {Group}.",
            StudentInfo.Tag, Context.ConnectionId, groupName);
    }

    public async Task LeaveSubmission(int submissionId)
    {
        var groupName = $"submission:{submissionId}";
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);
        logger.LogInformation("{Tag} SignalR client {ConnectionId} da roi group {Group}.",
            StudentInfo.Tag, Context.ConnectionId, groupName);
    }
}

sealed class NotificationStore
{
    private readonly ConcurrentDictionary<int, ConcurrentQueue<SubmissionNotification>> _bySubmission = new();
    private int _totalCount;

    public int TotalCount => Volatile.Read(ref _totalCount);

    public void Add(SubmissionNotification notification)
    {
        var queue = _bySubmission.GetOrAdd(notification.SubmissionId, _ => new ConcurrentQueue<SubmissionNotification>());
        queue.Enqueue(notification);
        Interlocked.Increment(ref _totalCount);
    }

    public SubmissionNotification? GetLatest(int submissionId)
    {
        if (!_bySubmission.TryGetValue(submissionId, out var queue))
            return null;

        var items = queue.ToArray();
        return items.Length > 0 ? items[^1] : null;
    }

    public IReadOnlyList<SubmissionNotification> GetBySubmission(int submissionId)
    {
        return _bySubmission.TryGetValue(submissionId, out var queue)
            ? queue.ToArray()
            : Array.Empty<SubmissionNotification>();
    }
}

sealed class RabbitMqGradedEventSubscriber(
    IConfiguration configuration,
    IHostEnvironment hostEnvironment,
    NotificationStore store,
    IHubContext<SubmissionHub> hubContext,
    ILogger<RabbitMqGradedEventSubscriber> logger) : BackgroundService
{
    private readonly SemaphoreSlim _fileLock = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hostName = configuration["RabbitMq:HostName"] ?? "localhost";
        var configuredPath = configuration["NotificationLog:FilePath"] ?? "notifications.jsonl";
        var logFilePath = Path.IsPathRooted(configuredPath)
            ? configuredPath
            : Path.Combine(hostEnvironment.ContentRootPath, configuredPath);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var factory = new ConnectionFactory
                {
                    HostName = hostName,
                    ClientProvidedName = $"Notification.Api-{StudentInfo.Mssv}"
                };

                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                await channel.ExchangeDeclareAsync(
                    exchange: MessagingNames.SubmissionEventsExchange,
                    type: ExchangeType.Topic,
                    durable: true,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    queue: MessagingNames.NotificationQueue,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.QueueBindAsync(
                    queue: MessagingNames.NotificationQueue,
                    exchange: MessagingNames.SubmissionEventsExchange,
                    routingKey: MessagingNames.SubmissionGradedRoutingKey,
                    cancellationToken: stoppingToken);

                await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

                logger.LogInformation(
                    "{Tag} Notification.Api dang lang nghe queue '{Queue}' (binding '{RoutingKey}'), log JSONL -> '{LogFile}'.",
                    StudentInfo.Tag,
                    MessagingNames.NotificationQueue,
                    MessagingNames.SubmissionGradedRoutingKey,
                    logFilePath);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());

                    SubmissionGradedEvent? evt;
                    try
                    {
                        evt = JsonSerializer.Deserialize<SubmissionGradedEvent>(rawJson, _jsonOptions);
                    }
                    catch (JsonException ex)
                    {
                        logger.LogError(ex, "{Tag} Loi giai ma JSON su kien submission.graded -> NACK (requeue=false).", StudentInfo.Tag);
                        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                        return;
                    }

                    if (evt is null)
                    {
                        logger.LogWarning("{Tag} Payload submission.graded null -> NACK (requeue=false).", StudentInfo.Tag);
                        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                        return;
                    }

                    var notification = new SubmissionNotification(
                        SubmissionId: evt.SubmissionId,
                        AssignmentId: evt.AssignmentId,
                        StudentId: evt.StudentId,
                        Score: evt.Score,
                        Status: "Graded",
                        Feedback: evt.Feedback,
                        GradedAt: evt.GradedAt,
                        NotifiedAt: DateTimeOffset.UtcNow);

                    // BT3: Ghi 1 dong JSON vao notifications.jsonl; neu loi I/O -> NACK voi requeue: false
                    try
                    {
                        var jsonLine = JsonSerializer.Serialize(notification) + Environment.NewLine;
                        await _fileLock.WaitAsync(stoppingToken);
                        try
                        {
                            await File.AppendAllTextAsync(logFilePath, jsonLine, Encoding.UTF8, stoppingToken);
                        }
                        finally
                        {
                            _fileLock.Release();
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(
                            ex,
                            "{Tag} [BT3] Khong the ghi log thong bao #{Id} vao '{LogFile}' -> BasicNackAsync(requeue: false) de tranh vong lap vo han.",
                            StudentInfo.Tag,
                            evt.SubmissionId,
                            logFilePath);
                        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                        return;
                    }

                    store.Add(notification);

                    var groupName = $"submission:{evt.SubmissionId}";
                    await hubContext.Clients.Group(groupName).SendAsync("SubmissionGraded", notification, stoppingToken);

                    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);

                    logger.LogInformation(
                        "{Tag} Da xu ly [submission.graded] #{Id} (score={Score}), ghi '{LogFile}' va day SignalR toi group '{Group}'.",
                        StudentInfo.Tag,
                        evt.SubmissionId,
                        evt.Score,
                        Path.GetFileName(logFilePath),
                        groupName);
                };

                await channel.BasicConsumeAsync(
                    queue: MessagingNames.NotificationQueue,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    "{Tag} Chua ket noi duoc RabbitMQ ({Message}). Thu lai sau 3 giay...",
                    StudentInfo.Tag,
                    ex.Message);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
