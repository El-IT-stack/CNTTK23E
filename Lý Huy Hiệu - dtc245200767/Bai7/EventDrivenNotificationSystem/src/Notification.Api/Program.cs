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

app.MapGet("/", () => new
{
    service = "Notification.Api",
    student = StudentInfo.Mssv,
    status = "running"
});

app.MapGet("/api/submissions/{submissionId:int}/notifications", (int submissionId, NotificationStore store) =>
    store.TryGet(submissionId, out var notification)
        ? Results.Ok(notification)
        : Results.NotFound(new { error = $"Chua co thong bao cho bai nop #{submissionId}" }));

app.MapHub<SubmissionHub>("/hubs/submissions");

app.Run();

public sealed class NotificationStore
{
    private readonly ConcurrentDictionary<int, SubmissionNotification> _items = new();

    public void Save(SubmissionNotification notification) =>
        _items[notification.SubmissionId] = notification;

    public bool TryGet(int submissionId, out SubmissionNotification? notification) =>
        _items.TryGetValue(submissionId, out notification);
}

public sealed class SubmissionHub : Hub
{
    public Task WatchSubmission(int submissionId)
    {
        Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] SignalR {Context.ConnectionId} dang theo doi submission:{submissionId}");
        return Groups.AddToGroupAsync(Context.ConnectionId, $"submission:{submissionId}");
    }
}

public sealed class RabbitMqGradedEventSubscriber(
    IConfiguration configuration,
    IHostEnvironment environment,
    NotificationStore store,
    IHubContext<SubmissionHub> hubContext) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };
    private static readonly SemaphoreSlim FileLock = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hostName = configuration["RabbitMq:HostName"] ?? "localhost";
        var port = configuration.GetValue<int?>("RabbitMq:Port") ?? 5673;
        var logFilePath = configuration["NotificationLogPath"]
            ?? Path.Combine(environment.ContentRootPath, "notifications.jsonl");

        var factory = new ConnectionFactory
        {
            HostName = hostName,
            Port = port,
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

        Console.WriteLine($"{StudentInfo.Tag} Notification.Api da lang nghe queue: {MessagingNames.NotificationQueue} | Log: {logFilePath}");

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            SubmissionGradedEvent? evt = null;
            try
            {
                var json = Encoding.UTF8.GetString(ea.Body.ToArray());
                evt = JsonSerializer.Deserialize<SubmissionGradedEvent>(json, JsonOptions);
            }
            catch (JsonException ex)
            {
                Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Loi JSON su kien: {ex.Message}");
            }

            if (evt is null)
            {
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            var notification = new SubmissionNotification(
                SubmissionId: evt.SubmissionId,
                StudentId: evt.StudentId,
                AssignmentCode: evt.AssignmentCode,
                Score: evt.Score,
                Feedback: evt.Feedback,
                Status: "Graded",
                GradedAt: evt.GradedAt);

            // BT3: ghi them 1 dong JSON vao notifications.jsonl; neu loi thi NACK requeue: false
            try
            {
                var jsonLine = JsonSerializer.Serialize(notification) + Environment.NewLine;
                await FileLock.WaitAsync(stoppingToken);
                try
                {
                    await File.AppendAllTextAsync(logFilePath, jsonLine, Encoding.UTF8, stoppingToken);
                }
                finally
                {
                    FileLock.Release();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Loi ghi notifications.jsonl cho bai #{evt.SubmissionId}: {ex.Message} -> NACK(requeue: false)");
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            store.Save(notification);

            await hubContext.Clients
                .Group($"submission:{evt.SubmissionId}")
                .SendAsync("SubmissionGraded", notification, cancellationToken: stoppingToken);

            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);

            Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da luu, ghi jsonl & day SignalR bai #{evt.SubmissionId}: {evt.Score}/10");
        };

        await channel.BasicConsumeAsync(
            queue: MessagingNames.NotificationQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Graceful shutdown
        }
    }
}
