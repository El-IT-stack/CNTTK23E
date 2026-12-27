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
builder.Services.AddSingleton<NotificationJournal>();
builder.Services.AddHostedService<RabbitMqGradedEventSubscriber>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "Notification.Api",
    student = StudentInfo.Mssv,
    status = "running"
}));

app.MapGet("/api/submissions/{submissionId:int}/notifications", (
    int submissionId,
    NotificationStore store) =>
{
    var notification = store.Get(submissionId);
    return notification is null ? Results.NotFound() : Results.Ok(notification);
});

app.MapHub<SubmissionHub>("/hubs/submissions");
app.Run();

public sealed class SubmissionHub : Hub
{
    public Task WatchSubmission(int submissionId)
    {
        if (submissionId <= 0)
            throw new HubException("submissionId must be positive.");

        return Groups.AddToGroupAsync(
            Context.ConnectionId,
            SubmissionGroups.ForSubmission(submissionId));
    }
}

public static class SubmissionGroups
{
    public static string ForSubmission(int submissionId) =>
        $"submission:{submissionId}";
}

public sealed class NotificationStore
{
    private readonly ConcurrentDictionary<int, SubmissionNotification> _items = new();

    public void Save(SubmissionGradedEvent gradedEvent)
    {
        _items[gradedEvent.SubmissionId] = new SubmissionNotification(
            gradedEvent.SubmissionId,
            gradedEvent.StudentId,
            gradedEvent.Score,
            gradedEvent.Status,
            gradedEvent.GradedAt);
    }

    public SubmissionNotification? Get(int submissionId) =>
        _items.GetValueOrDefault(submissionId);
}

public sealed class NotificationJournal(IHostEnvironment environment)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _path = Path.GetFullPath(
        Environment.GetEnvironmentVariable("Notifications__LogPath")
        ?? Path.Combine(environment.ContentRootPath, "notifications.jsonl"));

    public async Task AppendAsync(
        SubmissionGradedEvent gradedEvent,
        CancellationToken cancellationToken)
    {
        var line = JsonSerializer.Serialize(gradedEvent) + Environment.NewLine;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await File.AppendAllTextAsync(_path, line, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }
}

public sealed class RabbitMqGradedEventSubscriber(
    IConfiguration configuration,
    NotificationStore store,
    NotificationJournal journal,
    IHubContext<SubmissionHub> hubContext,
    ILogger<RabbitMqGradedEventSubscriber> logger) : BackgroundService
{
    private readonly string _hostName = configuration["RabbitMq:HostName"] ?? "localhost";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = _hostName,
            ClientProvidedName = $"Notification.Api-{StudentInfo.Mssv}"
        };

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel =
            await connection.CreateChannelAsync(cancellationToken: stoppingToken);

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
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.QueueBindAsync(
            queue: MessagingNames.NotificationQueue,
            exchange: MessagingNames.SubmissionEventsExchange,
            routingKey: MessagingNames.SubmissionGradedRoutingKey,
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            SubmissionGradedEvent? gradedEvent;
            try
            {
                var json = Encoding.UTF8.GetString(eventArgs.Body.Span);
                gradedEvent = JsonSerializer.Deserialize<SubmissionGradedEvent>(json);
            }
            catch (JsonException exception)
            {
                logger.LogError(exception, "Invalid submission.graded event JSON.");
                await channel.BasicNackAsync(
                    eventArgs.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            if (gradedEvent is null)
            {
                await channel.BasicNackAsync(
                    eventArgs.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            try
            {
                await journal.AppendAsync(gradedEvent, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Could not write notification journal.");
                await channel.BasicNackAsync(
                    eventArgs.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            store.Save(gradedEvent);
            var notification = new SubmissionNotification(
                gradedEvent.SubmissionId,
                gradedEvent.StudentId,
                gradedEvent.Score,
                gradedEvent.Status,
                gradedEvent.GradedAt);

            try
            {
                await hubContext.Clients
                    .Group(SubmissionGroups.ForSubmission(gradedEvent.SubmissionId))
                    .SendAsync("SubmissionGraded", notification, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Could not send SignalR notification for {SubmissionId}.",
                    gradedEvent.SubmissionId);
            }

            logger.LogInformation(
                "{Tag} Nhan event submission.graded: submission {SubmissionId} score={Score} -> da ghi journal va gui SignalR",
                StudentInfo.Tag, gradedEvent.SubmissionId, gradedEvent.Score);

            await channel.BasicAckAsync(
                eventArgs.DeliveryTag,
                multiple: false,
                cancellationToken: stoppingToken);
        };

        await channel.BasicConsumeAsync(
            queue: MessagingNames.NotificationQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("{Tag} Notification.Api dang nghe event {RoutingKey}",
            StudentInfo.Tag, MessagingNames.SubmissionGradedRoutingKey);

        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
