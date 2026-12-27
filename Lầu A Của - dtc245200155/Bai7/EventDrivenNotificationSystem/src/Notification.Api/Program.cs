using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration
    .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

builder.Services.AddSingleton<NotificationStore>();
builder.Services.AddSignalR();
builder.Services.AddHostedService<RabbitMqGradedEventSubscriber>();

var app = builder.Build();

// Ca 2: GET / trả thông tin service và MSSV
app.MapGet("/", () => Results.Ok(new
{
    service = "Notification.Api",
    mssv = StudentInfo.Mssv,
    student = StudentInfo.FullName,
    queue = MessagingNames.NotificationQueue,
    exchange = MessagingNames.SubmissionEventsExchange,
    routingKey = MessagingNames.SubmissionGradedRoutingKey,
    hub = "/hubs/submissions",
    status = "running"
}));

// Ca 5 & Ca 6: GET /api/submissions/{submissionId}/notifications
app.MapGet("/api/submissions/{submissionId:int}/notifications", (int submissionId, NotificationStore store) =>
{
    if (!store.TryGet(submissionId, out var notification) || notification is null)
    {
        return Results.NotFound(new
        {
            error = "NOTIFICATION_NOT_FOUND",
            message = $"Chua co thong bao cham bai cho SubmissionId = #{submissionId}"
        });
    }

    return Results.Ok(notification);
});

// SignalR Hub tại /hubs/submissions
app.MapHub<SubmissionHub>("/hubs/submissions");

app.Run();

// ═══════════════════════════════════════════════════════════════
// NotificationStore: lưu thông báo chấm bài theo SubmissionId
// ═══════════════════════════════════════════════════════════════
public sealed class NotificationStore
{
    private readonly ConcurrentDictionary<int, SubmissionNotification> _items = new();

    public void Save(SubmissionNotification notification) =>
        _items[notification.SubmissionId] = notification;

    public bool TryGet(int submissionId, out SubmissionNotification? notification) =>
        _items.TryGetValue(submissionId, out notification);
}

// ═══════════════════════════════════════════════════════════════
// SubmissionHub: nhóm theo mã bài nộp submission:{submissionId}
// ═══════════════════════════════════════════════════════════════
public sealed class SubmissionHub : Hub
{
    private readonly ILogger<SubmissionHub> _logger;

    public SubmissionHub(ILogger<SubmissionHub> logger) => _logger = logger;

    public static string GroupName(int submissionId) => $"submission:{submissionId}";

    public async Task WatchSubmission(int submissionId)
    {
        var group = GroupName(submissionId);
        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        _logger.LogInformation(
            "[SubmissionHub-{Mssv}] Connection {ConnId} da dang ky theo doi nhom '{Group}'.",
            StudentInfo.Mssv, Context.ConnectionId[..Math.Min(8, Context.ConnectionId.Length)], group);
    }
}

// ═══════════════════════════════════════════════════════════════
// RabbitMqGradedEventSubscriber: BackgroundService nhận submission.graded
// Lưu NotificationStore + ghi notifications.jsonl (BT3) + đẩy SignalR theo nhóm
// ═══════════════════════════════════════════════════════════════
public sealed class RabbitMqGradedEventSubscriber : BackgroundService
{
    private readonly IConfiguration _config;
    private readonly NotificationStore _store;
    private readonly IHubContext<SubmissionHub> _hubContext;
    private readonly ILogger<RabbitMqGradedEventSubscriber> _logger;
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private IConnection? _connection;
    private IChannel? _channel;

    public RabbitMqGradedEventSubscriber(
        IConfiguration config,
        NotificationStore store,
        IHubContext<SubmissionHub> hubContext,
        ILogger<RabbitMqGradedEventSubscriber> logger)
    {
        _config = config;
        _store = store;
        _hubContext = hubContext;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST")
            ?? _config["RabbitMq:HostName"]
            ?? "localhost";
        var userName = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "guest";
        var password = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? "guest";
        var logFileName = _config["NotificationsLogFile"] ?? "notifications.jsonl";
        var logFilePath = Path.IsPathRooted(logFileName)
            ? logFileName
            : Path.Combine(AppContext.BaseDirectory, logFileName);

        var clientName = StudentInfo.ClientName("Notification.Api");

        var factory = new ConnectionFactory
        {
            HostName = hostName,
            UserName = userName,
            Password = password,
            ClientProvidedName = clientName
        };

        _connection = await factory.CreateConnectionAsync(stoppingToken);
        _channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await _channel.ExchangeDeclareAsync(
            exchange: MessagingNames.SubmissionEventsExchange,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: stoppingToken);

        // Queue bền cho Notification.Api: durable = true, exclusive = false, autoDelete = false
        await _channel.QueueDeclareAsync(
            queue: MessagingNames.NotificationQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await _channel.QueueBindAsync(
            queue: MessagingNames.NotificationQueue,
            exchange: MessagingNames.SubmissionEventsExchange,
            routingKey: MessagingNames.SubmissionGradedRoutingKey,
            arguments: null,
            cancellationToken: stoppingToken);

        await _channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());
            SubmissionGradedEvent? evt;
            try
            {
                evt = JsonSerializer.Deserialize<SubmissionGradedEvent>(rawJson, _jsonOptions);
                if (evt is null || evt.SubmissionId <= 0)
                    throw new JsonException("SubmissionGradedEvent khong hop le.");
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(
                    "[{Client}] [NACK requeue=false] Su kien JSON hong: {Error}",
                    clientName, ex.Message);
                await _channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            var notification = new SubmissionNotification(
                SubmissionId: evt.SubmissionId,
                AssignmentId: evt.AssignmentId,
                StudentId: evt.StudentId,
                Score: evt.Score,
                Status: evt.Status,
                GradedAt: evt.GradedAt,
                Message: $"Bai nop #{evt.SubmissionId} cua {evt.StudentId} da cham xong: {evt.Score}/10 ({evt.Status}).");

            // BT3: Ghi nhật ký sự kiện vào notifications.jsonl bằng File.AppendAllTextAsync
            // Nếu ghi file lỗi (vd: ổ đĩa đầy / không có quyền), NACK requeue = false để tránh vòng lặp vô hạn làm treo queue
            try
            {
                var line = JsonSerializer.Serialize(notification, _jsonOptions) + Environment.NewLine;
                await File.AppendAllTextAsync(logFilePath, line, Encoding.UTF8, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "[{Client}] [NACK requeue=false] Loi ghi file '{Path}' cho #{Id} -> loai bo de tranh vong lap vo han.",
                    clientName, logFilePath, evt.SubmissionId);
                await _channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            // Lưu vào NotificationStore
            _store.Save(notification);

            // Đẩy thông báo SignalR chỉ đến đúng nhóm submission:{submissionId}
            var group = SubmissionHub.GroupName(evt.SubmissionId);
            await _hubContext.Clients.Group(group).SendAsync("SubmissionGraded", notification, stoppingToken);

            _logger.LogInformation(
                "[{Client}] Nhan [{Key}] EventId={EventId} | #{Id} | SV={StudentId} | Score={Score}/10 -> Da luu, ghi jsonl & day SignalR toi '{Group}'.",
                clientName, ea.RoutingKey, evt.EventId, evt.SubmissionId, evt.StudentId, evt.Score, group);

            await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
        };

        await _channel.BasicConsumeAsync(
            queue: MessagingNames.NotificationQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "[{Client}] Dang lang nghe queue '{Queue}' (bind '{Key}' <- '{Exchange}').",
            clientName, MessagingNames.NotificationQueue, MessagingNames.SubmissionGradedRoutingKey, MessagingNames.SubmissionEventsExchange);

        try { await Task.Delay(Timeout.Infinite, stoppingToken); } catch (OperationCanceledException) { }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_channel is not null) { try { await _channel.DisposeAsync(); } catch { } }
        if (_connection is not null) { try { await _connection.DisposeAsync(); } catch { } }
        await base.StopAsync(cancellationToken);
    }
}
