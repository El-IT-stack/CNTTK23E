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
app.MapGet("/api/submissions/{id:int}/notifications", (int id, NotificationStore store) => store.Get(id) is { } n ? Results.Ok(n) : Results.NotFound());
app.MapHub<SubmissionHub>("/hubs/submissions");
app.Run();

public sealed class SubmissionHub : Hub
{
    public Task WatchSubmission(int id) => Groups.AddToGroupAsync(Context.ConnectionId, $"submission:{id}");
}

public sealed class NotificationStore
{
    private readonly ConcurrentDictionary<int, SubmissionNotification> _items = new();
    public void Save(SubmissionGradedEvent e) => _items[e.SubmissionId] = new(e.SubmissionId, e.StudentId, e.Score, e.Status, e.GradedAt);
    public SubmissionNotification? Get(int id) => _items.GetValueOrDefault(id);
}

public sealed class RabbitMqGradedEventSubscriber(IConfiguration configuration, NotificationStore store, IHubContext<SubmissionHub> hub, ILogger<RabbitMqGradedEventSubscriber> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory { HostName = configuration["RabbitMq:HostName"] ?? "localhost", ClientProvidedName = $"Notification.Api-{StudentInfo.Mssv}" };
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange, ExchangeType.Topic, true, false, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(MessagingNames.NotificationQueue, true, false, false, cancellationToken: stoppingToken);
        await channel.QueueBindAsync(MessagingNames.NotificationQueue, MessagingNames.SubmissionEventsExchange, MessagingNames.SubmissionGradedRoutingKey, cancellationToken: stoppingToken);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                var e = JsonSerializer.Deserialize<SubmissionGradedEvent>(Encoding.UTF8.GetString(delivery.Body.Span));
                if (e is null) { await channel.BasicNackAsync(delivery.DeliveryTag, false, false, stoppingToken); return; }
                store.Save(e);
                var notification = new SubmissionNotification(e.SubmissionId, e.StudentId, e.Score, e.Status, e.GradedAt);
                await hub.Clients.Group($"submission:{e.SubmissionId}").SendAsync("SubmissionGraded", notification, stoppingToken);
                logger.LogInformation("{Tag} Nhan event submission.graded: submission {Id} score={Score}", StudentInfo.Tag, e.SubmissionId, e.Score);
                await channel.BasicAckAsync(delivery.DeliveryTag, false, stoppingToken);
            }
            catch (JsonException ex) { logger.LogError(ex, "Invalid graded event JSON"); await channel.BasicNackAsync(delivery.DeliveryTag, false, false, stoppingToken); }
        };
        await channel.BasicConsumeAsync(MessagingNames.NotificationQueue, false, consumer, stoppingToken);
        logger.LogInformation("{Tag} Notification.Api dang nghe event {Key}", StudentInfo.Tag, MessagingNames.SubmissionGradedRoutingKey);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
