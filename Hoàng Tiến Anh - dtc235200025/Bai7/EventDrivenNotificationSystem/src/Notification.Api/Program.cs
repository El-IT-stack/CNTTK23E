using System.Collections.Concurrent;
using System.Text.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddSignalR();
builder.Services.AddSingleton<NotificationStore>();
builder.Services.AddHostedService<RabbitMqGradedEventSubscriber>();
var app = builder.Build();
app.MapGet("/", () => Results.Ok(new { service = "Notification.Api", student = StudentInfo.Mssv, status = "running" }));
app.MapGet("/api/submissions/{submissionId:int}/notifications", (int submissionId, NotificationStore store) =>
    store.Get(submissionId) is { } notification ? Results.Ok(notification) : Results.NotFound());
app.MapHub<SubmissionHub>("/hubs/submissions");
app.Run();

public sealed class SubmissionHub : Hub
{
    public Task WatchSubmission(int submissionId)
    {
        Console.WriteLine($"{StudentInfo.Tag} Ket noi {Context.ConnectionId} theo doi submission:{submissionId}");
        return Groups.AddToGroupAsync(Context.ConnectionId, SubmissionGroups.ForSubmission(submissionId));
    }
}
public static class SubmissionGroups
{
    public static string ForSubmission(int id) => $"submission:{id}";
}
public sealed class NotificationStore
{
    private readonly ConcurrentDictionary<int, SubmissionNotification> _items = new();
    public void Save(SubmissionNotification item) => _items[item.SubmissionId] = item;
    public SubmissionNotification? Get(int id) => _items.GetValueOrDefault(id);
}

public sealed class RabbitMqGradedEventSubscriber(IConfiguration configuration, NotificationStore store,
    IHubContext<SubmissionHub> hub, IHostEnvironment environment,
    ILogger<RabbitMqGradedEventSubscriber> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory { HostName = configuration["RabbitMq:HostName"] ?? "localhost", ClientProvidedName = $"Notification.Api-{StudentInfo.Mssv}" };
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic, true, false, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(MessagingNames.NotificationQueue, true, false, false, cancellationToken: stoppingToken);
        await channel.QueueBindAsync(MessagingNames.NotificationQueue, MessagingNames.SubmissionEventsExchange, MessagingNames.SubmissionGradedRoutingKey, cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);
        var journalPath = configuration["Notifications:LogPath"] ?? Path.Combine(environment.ContentRootPath, "notifications.jsonl");
        logger.LogInformation("{Tag} JSONL: {Path}", StudentInfo.Tag, journalPath);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            SubmissionGradedEvent? evt;
            try { evt = JsonSerializer.Deserialize<SubmissionGradedEvent>(delivery.Body.Span); }
            catch (JsonException ex)
            {
                logger.LogWarning(ex, "JSON khong hop le, NACK requeue=false");
                await channel.BasicNackAsync(delivery.DeliveryTag, false, false, stoppingToken);
                return;
            }
            if (evt is null)
            {
                await channel.BasicNackAsync(delivery.DeliveryTag, false, false, stoppingToken);
                return;
            }
            // BT3: ghi file trước khi lưu/đẩy/ACK. Lỗi quyền hoặc đĩa không tự hết khi giao lại.
            try
            {
                await File.AppendAllTextAsync(journalPath, JsonSerializer.Serialize(evt) + Environment.NewLine, stoppingToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogError(ex, "{Tag} Ghi JSONL that bai: NACK requeue=false, submission {Id}", StudentInfo.Tag, evt.SubmissionId);
                await channel.BasicNackAsync(delivery.DeliveryTag, false, false, stoppingToken);
                return;
            }
            var notification = new SubmissionNotification(evt.SubmissionId, evt.StudentId, evt.Score, evt.Status, evt.GradedAt);
            store.Save(notification);
            await hub.Clients.Group(SubmissionGroups.ForSubmission(evt.SubmissionId)).SendAsync("SubmissionGraded", notification, stoppingToken);
            logger.LogInformation("{Tag} Nhan event submission.graded: submission {Id} score={Score} -> da gui SignalR nhom submission:{Id}", StudentInfo.Tag, evt.SubmissionId, evt.Score, evt.SubmissionId);
            await channel.BasicAckAsync(delivery.DeliveryTag, false, stoppingToken);
        };
        await channel.BasicConsumeAsync(MessagingNames.NotificationQueue, false, consumer, stoppingToken);
        logger.LogInformation("{Tag} Notification.Api dang nghe event {RoutingKey}", StudentInfo.Tag, MessagingNames.SubmissionGradedRoutingKey);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
