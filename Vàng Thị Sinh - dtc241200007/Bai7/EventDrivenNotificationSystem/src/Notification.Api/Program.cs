// ===== Bước 6: Notification.Api – BÊN NHẬN SỰ KIỆN (chưa có SignalR) =====
// Chỉ có vai trò (1): BackgroundService nghe RabbitMQ, lưu vào kho, cho đọc lại bằng GET.
// Bước 7 sẽ thêm vai trò (2): SignalR hub đẩy thông báo tới máy khách.
// Chạy: dotnet run --project src/Notification.Api   (cổng 5300)
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<NotificationStore>();
builder.Services.AddHostedService<RabbitMqGradedEventSubscriber>();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "Notification.Api",
    student = StudentInfo.Mssv,
    status = "running"
}));

// Đọc lại thông báo đã nhận (để kiểm tra bằng requests.http)
app.MapGet("/api/submissions/{submissionId:int}/notifications", (
    int submissionId,
    NotificationStore store) =>
{
    var message = store.Get(submissionId);
    return message is null ? Results.NotFound() : Results.Ok(message);
});

app.Run();

// Kho trong bộ nhớ (hệ thống thật: CSDL hoặc cache dùng chung)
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

// ===== Mã nguồn 7.11: dịch vụ nền subscribe sự kiện chấm xong =====
public sealed class RabbitMqGradedEventSubscriber(
    IConfiguration configuration,
    NotificationStore store,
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
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        // (1) cùng exchange với worker
        await channel.ExchangeDeclareAsync(
            exchange: MessagingNames.SubmissionEventsExchange,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: stoppingToken);

        // (2) hàng đợi RIÊNG, BỀN (durable) -> tắt dịch vụ vẫn giữ sự kiện chờ
        await channel.QueueDeclareAsync(
            queue: MessagingNames.NotificationQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        // (3) bind với routing key submission.graded
        await channel.QueueBindAsync(
            queue: MessagingNames.NotificationQueue,
            exchange: MessagingNames.SubmissionEventsExchange,
            routingKey: MessagingNames.SubmissionGradedRoutingKey,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            var json = Encoding.UTF8.GetString(eventArgs.Body.Span);
            var gradedEvent = JsonSerializer.Deserialize<SubmissionGradedEvent>(json);

            if (gradedEvent is null)
            {
                await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            store.Save(gradedEvent);

            logger.LogInformation(
                "{Tag} Nhan event submission.graded: submission {SubmissionId} score={Score} -> da luu",
                StudentInfo.Tag, gradedEvent.SubmissionId, gradedEvent.Score);

            // Lưu xong mới ack
            await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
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
