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
app.MapGet("/", () => Results.Ok(new { service = "Notification.Api", student = StudentInfo.Mssv, status = "running" }));
app.MapGet("/api/submissions/{submissionId:int}/notifications", (int submissionId, NotificationStore store) =>
{
    var notification = store.Get(submissionId);
    return notification is null ? Results.NotFound() : Results.Ok(notification);
});
app.MapHub<SubmissionHub>("/hubs/submissions");
app.Run();

public sealed class SubmissionHub : Hub
{
    public Task WatchSubmission(int submissionId) =>
        Groups.AddToGroupAsync(Context.ConnectionId, SubmissionGroups.ForSubmission(submissionId));
}
public static class SubmissionGroups
{
    public static string ForSubmission(int id) => $"submission:{id}";
}
public sealed class NotificationStore
{
    private readonly ConcurrentDictionary<int, SubmissionNotification> _items = new();
    public void Save(SubmissionGradedEvent evt) =>
        _items[evt.SubmissionId] = new(evt.SubmissionId, evt.StudentId, evt.Score, evt.Status, evt.GradedAt);
    public SubmissionNotification? Get(int id) => _items.GetValueOrDefault(id);
}
public sealed class RabbitMqGradedEventSubscriber(IConfiguration configuration, NotificationStore store,
    IHubContext<SubmissionHub> hub, ILogger<RabbitMqGradedEventSubscriber> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMq:HostName"] ?? "localhost",
            ClientProvidedName = $"Notification.Api-{StudentInfo.Mssv}"
        };
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic,
            durable: true, autoDelete: false, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(MessagingNames.NotificationQueue, durable: true, exclusive: false,
            autoDelete: false, cancellationToken: stoppingToken);
        await channel.QueueBindAsync(MessagingNames.NotificationQueue, MessagingNames.SubmissionEventsExchange,
            MessagingNames.SubmissionGradedRoutingKey, cancellationToken: stoppingToken);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, args) =>
        {
            var json = Encoding.UTF8.GetString(args.Body.Span);
            var evt = JsonSerializer.Deserialize<SubmissionGradedEvent>(json);
            if (evt is null)
            {
                await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }
            // BT3: lưu nhật ký trước khi xác nhận nhận tin.
            try
            {
                await File.AppendAllTextAsync(Path.Combine(AppContext.BaseDirectory, "notifications.jsonl"),
                    json + Environment.NewLine, stoppingToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogError(ex, "Khong ghi duoc nhat ky thong bao");
                await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
                return;
            }
            store.Save(evt);
            var notification = store.Get(evt.SubmissionId)!;
            await hub.Clients.Group(SubmissionGroups.ForSubmission(evt.SubmissionId))
                .SendAsync("SubmissionGraded", notification, stoppingToken);
            logger.LogInformation("{Tag} Nhan event submission.graded: submission {SubmissionId} score={Score} -> da gui SignalR",
                StudentInfo.Tag, evt.SubmissionId, evt.Score);
            await channel.BasicAckAsync(args.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
        };
        await channel.BasicConsumeAsync(MessagingNames.NotificationQueue, autoAck: false, consumer: consumer,
            cancellationToken: stoppingToken);
        logger.LogInformation("{Tag} Notification.Api dang nghe event {RoutingKey}", StudentInfo.Tag,
            MessagingNames.SubmissionGradedRoutingKey);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
