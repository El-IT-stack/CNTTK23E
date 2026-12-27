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
builder.Services.AddHostedService<RabbitSubscriber>();
var app = builder.Build();
app.MapGet("/", () => Results.Ok(new { service = "Notification.Api", student = StudentInfo.Mssv, status = "running" }));
app.MapGet("/api/submissions/{id:int}/notifications", (int id, NotificationStore store) => store.Get(id) is { } value ? Results.Ok(value) : Results.NotFound());
app.MapHub<SubmissionHub>("/hubs/submissions");
app.Run();

public sealed class SubmissionHub : Hub
{
    public Task WatchSubmission(int submissionId) => Groups.AddToGroupAsync(Context.ConnectionId, $"submission:{submissionId}");
}
public sealed class NotificationStore
{
    private readonly ConcurrentDictionary<int, SubmissionNotification> _items = new();
    public void Save(SubmissionGradedEvent e) => _items[e.SubmissionId] = new(e.SubmissionId, e.StudentId, e.Score, e.Status, e.GradedAt);
    public SubmissionNotification? Get(int id) => _items.GetValueOrDefault(id);
}
public sealed class RabbitSubscriber(IConfiguration config, NotificationStore store, IHubContext<SubmissionHub> hub, ILogger<RabbitSubscriber> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory { HostName = config["RabbitMq:HostName"] ?? "localhost", ClientProvidedName = $"Notification.Api-{StudentInfo.Mssv}" };
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(MessagingNames.NotificationQueue, durable: true, exclusive: false, autoDelete: false, arguments: null, cancellationToken: stoppingToken);
        await channel.QueueBindAsync(MessagingNames.NotificationQueue, MessagingNames.SubmissionEventsExchange, MessagingNames.SubmissionGradedRoutingKey, cancellationToken: stoppingToken);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            SubmissionGradedEvent? e;
            try { e = JsonSerializer.Deserialize<SubmissionGradedEvent>(Encoding.UTF8.GetString(delivery.Body.Span)); }
            catch (JsonException) { await channel.BasicNackAsync(delivery.DeliveryTag, false, false, cancellationToken: stoppingToken); return; }
            if (e is null) { await channel.BasicNackAsync(delivery.DeliveryTag, false, false, cancellationToken: stoppingToken); return; }
            try
            {
                var line = JsonSerializer.Serialize(e) + Environment.NewLine;
                await File.AppendAllTextAsync("notifications.jsonl", line, stoppingToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogError(exception, "{Tag} Khong ghi duoc notifications.jsonl; nack khong requeue", StudentInfo.Tag);
                await channel.BasicNackAsync(delivery.DeliveryTag, false, false, cancellationToken: stoppingToken);
                return;
            }
            store.Save(e);
            await hub.Clients.Group($"submission:{e.SubmissionId}").SendAsync("SubmissionGraded", store.Get(e.SubmissionId), stoppingToken);
            logger.LogInformation("{Tag} Nhan submission.graded cho {Id}, score={Score}", StudentInfo.Tag, e.SubmissionId, e.Score);
            await channel.BasicAckAsync(delivery.DeliveryTag, false, cancellationToken: stoppingToken);
        };
        await channel.BasicConsumeAsync(MessagingNames.NotificationQueue, autoAck: false, consumer, cancellationToken: stoppingToken);
        logger.LogInformation("{Tag} Dang lang nghe {Key}", StudentInfo.Tag, MessagingNames.SubmissionGradedRoutingKey);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
