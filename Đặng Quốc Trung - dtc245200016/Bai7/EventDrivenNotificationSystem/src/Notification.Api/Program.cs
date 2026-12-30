using System.Collections.Concurrent;
using System.Text;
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
app.MapGet("/", () => Results.Ok(new
{
    service = "Notification.Api", student = StudentInfo.Mssv, status = "running"
}));
app.MapGet("/api/submissions/{submissionId:int}/notifications",
    (int submissionId, NotificationStore store) =>
    {
        var message = store.Get(submissionId);
        return message is null ? Results.NotFound() : Results.Ok(message);
    });
app.MapHub<SubmissionHub>("/hubs/submissions");
app.Run();

public sealed class SubmissionHub : Hub
{
    public Task WatchSubmission(int submissionId)
    {
        Console.WriteLine($"{StudentInfo.Tag} Ket noi {Context.ConnectionId} theo doi {SubmissionGroups.ForSubmission(submissionId)}");
        return Groups.AddToGroupAsync(Context.ConnectionId,
            SubmissionGroups.ForSubmission(submissionId));
    }
}

public static class SubmissionGroups
{
    public static string ForSubmission(int submissionId) => $"submission:{submissionId}";
}

public sealed class NotificationStore
{
    private readonly ConcurrentDictionary<int, SubmissionNotification> _items = new();
    public void Save(SubmissionGradedEvent gradedEvent)
    {
        _items[gradedEvent.SubmissionId] = new SubmissionNotification(gradedEvent.SubmissionId,
            gradedEvent.StudentId, gradedEvent.Score, gradedEvent.Status, gradedEvent.GradedAt);
    }
    public SubmissionNotification? Get(int submissionId) => _items.GetValueOrDefault(submissionId);
}

public sealed class RabbitMqGradedEventSubscriber(IConfiguration configuration,
    IHostEnvironment environment, NotificationStore store, IHubContext<SubmissionHub> hubContext,
    ILogger<RabbitMqGradedEventSubscriber> logger) : BackgroundService
{
    private readonly string _hostName = configuration["RabbitMq:HostName"] ?? "localhost";
    private readonly string _logPath = Path.IsPathRooted(configuration["NotificationLog:Path"] ?? "notifications.jsonl")
        ? configuration["NotificationLog:Path"]!
        : Path.Combine(environment.ContentRootPath, configuration["NotificationLog:Path"] ?? "notifications.jsonl");
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = _hostName,
            ClientProvidedName = $"Notification.Api-{StudentInfo.Mssv}"
        };
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.ExchangeDeclareAsync(MessagingNames.SubmissionEventsExchange,
            ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(MessagingNames.NotificationQueue, durable: true,
            exclusive: false, autoDelete: false, arguments: null, cancellationToken: stoppingToken);
        await channel.QueueBindAsync(MessagingNames.NotificationQueue,
            MessagingNames.SubmissionEventsExchange, MessagingNames.SubmissionGradedRoutingKey,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            SubmissionGradedEvent? gradedEvent;
            var json = Encoding.UTF8.GetString(eventArgs.Body.Span);
            try
            {
                gradedEvent = JsonSerializer.Deserialize<SubmissionGradedEvent>(json);
            }
            catch (JsonException)
            {
                await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false,
                    requeue: false, cancellationToken: stoppingToken);
                return;
            }
            if (gradedEvent is null)
            {
                await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false,
                    requeue: false, cancellationToken: stoppingToken);
                return;
            }
            try
            {
                await File.AppendAllTextAsync(_logPath, json + Environment.NewLine, stoppingToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogError(exception, "{Tag} Khong ghi duoc notifications.jsonl cho submission {SubmissionId}",
                    StudentInfo.Tag, gradedEvent.SubmissionId);
                await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false,
                    requeue: false, cancellationToken: stoppingToken);
                return;
            }
            store.Save(gradedEvent);
            var notification = new SubmissionNotification(gradedEvent.SubmissionId,
                gradedEvent.StudentId, gradedEvent.Score, gradedEvent.Status, gradedEvent.GradedAt);
            await hubContext.Clients.Group(SubmissionGroups.ForSubmission(gradedEvent.SubmissionId))
                .SendAsync("SubmissionGraded", notification, stoppingToken);
            logger.LogInformation("{Tag} Nhan event submission.graded: submission {SubmissionId} score={Score} -> da gui SignalR nhom submission:{SubmissionId}",
                StudentInfo.Tag, gradedEvent.SubmissionId, gradedEvent.Score, gradedEvent.SubmissionId);
            await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false,
                cancellationToken: stoppingToken);
        };
        await channel.BasicConsumeAsync(MessagingNames.NotificationQueue, autoAck: false,
            consumer: consumer, cancellationToken: stoppingToken);
        logger.LogInformation("{Tag} Notification.Api dang nghe event {RoutingKey}",
            StudentInfo.Tag, MessagingNames.SubmissionGradedRoutingKey);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
