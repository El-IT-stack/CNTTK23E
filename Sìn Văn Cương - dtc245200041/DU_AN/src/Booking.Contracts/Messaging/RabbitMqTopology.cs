using RabbitMQ.Client;

namespace Booking.Contracts.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";
    public string HostName { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public int MaxRetries { get; set; } = 3;
    public ushort PrefetchCount { get; set; } = 1;
}

/// <summary>
/// Tên queue, exchange, routing key dùng chung theo Chương 6 &amp; 7.
/// </summary>
public static class RabbitMqTopology
{
    // Chương 6: Queue công việc cấp số thứ tự
    public const string IssueNumberQueue = "appointments.issue-number";
    public const string IssueNumberRetryQueue = "appointments.issue-number.retry";
    public const string IssueNumberDlq = "appointments.issue-number.dlq";
    public const string IssueNumberDlx = "appointments.dlx";
    public const string IssueNumberRetryRoutingKey = "appointments.issue-number.retry";
    public const string IssueNumberDlqRoutingKey = "appointments.issue-number.dlq";

    // Chương 7: Topic Exchange sự kiện nghiệp vụ hàng đợi
    public const string QueueEventsExchange = "clinic.queue.events";
    public const string NotificationQueue = "notification.queue-events";
    public const string NotificationDlq = "notification.queue-events.dlq";

    public static class RoutingKeys
    {
        public const string TicketIssued = "queue.ticket.issued";
        public const string TurnCalled = "queue.turn.called";
        public const string TurnUpdated = "queue.turn.updated";
        public const string AppointmentCancelled = "appointment.cancelled";
        public const string TicketCompleted = "queue.ticket.completed";
    }

    public static ConnectionFactory CreateFactory(RabbitMqOptions opt) => new()
    {
        HostName = opt.HostName,
        Port = opt.Port,
        UserName = opt.UserName,
        Password = opt.Password,
        VirtualHost = opt.VirtualHost,
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
        RequestedHeartbeat = TimeSpan.FromSeconds(30)
    };

    /// <summary>
    /// Khai báo đầy đủ Durable Queue, Retry Queue (TTL) và Dead Letter Queue (Chương 6).
    /// </summary>
    public static async Task DeclareJobTopologyAsync(IChannel channel, CancellationToken ct = default)
    {
        await channel.ExchangeDeclareAsync(
            exchange: IssueNumberDlx,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: IssueNumberDlq,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: ct);

        await channel.QueueBindAsync(IssueNumberDlq, IssueNumberDlx, IssueNumberDlqRoutingKey, cancellationToken: ct);

        // Retry queue: chờ 5 giây rồi tự động đẩy lại vào queue chính
        await channel.QueueDeclareAsync(
            queue: IssueNumberRetryQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-message-ttl"] = 5000,
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = IssueNumberQueue
            },
            cancellationToken: ct);

        await channel.QueueBindAsync(IssueNumberRetryQueue, IssueNumberDlx, IssueNumberRetryRoutingKey, cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: IssueNumberQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = IssueNumberDlx,
                ["x-dead-letter-routing-key"] = IssueNumberDlqRoutingKey
            },
            cancellationToken: ct);
    }

    /// <summary>
    /// Khai báo Topic Exchange phát sự kiện và queue riêng cho Notification Service (Chương 7).
    /// </summary>
    public static async Task DeclareEventTopologyAsync(IChannel channel, CancellationToken ct = default)
    {
        await channel.ExchangeDeclareAsync(
            exchange: QueueEventsExchange,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: NotificationDlq,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: NotificationQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = NotificationDlq
            },
            cancellationToken: ct);

        await channel.QueueBindAsync(NotificationQueue, QueueEventsExchange, "queue.#", cancellationToken: ct);
        await channel.QueueBindAsync(NotificationQueue, QueueEventsExchange, "appointment.#", cancellationToken: ct);
    }
}
