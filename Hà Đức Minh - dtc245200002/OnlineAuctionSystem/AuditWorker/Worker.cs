using System.Text;
using System.Text.Json;
using Dapper;
using MySqlConnector;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

public record AuctionEvent(
    string EventType,
    int AuctionId,
    string? BidderName,
    decimal? Amount,
    string Message,
    DateTime EventTime
);

public class Worker : BackgroundService
{
    private readonly IConfiguration _config;
    private readonly ILogger<Worker> _logger;

    public Worker(IConfiguration config, ILogger<Worker> logger)
    {
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hostName = _config["RabbitMQ:HostName"] ?? "localhost";
        var connStr = _config.GetConnectionString("MySql")!;

        var factory = new ConnectionFactory { HostName = hostName };
        using var conn = factory.CreateConnection();
        using var channel = conn.CreateModel();

        channel.ExchangeDeclare("auction_events", ExchangeType.Fanout, durable: true);
        channel.QueueDeclare("audit_worker_queue", durable: true, exclusive: false, autoDelete: false);
        channel.QueueBind("audit_worker_queue", "auction_events", "");

        var consumer = new EventingBasicConsumer(channel);
        consumer.Received += async (_, ea) =>
        {
            var json = Encoding.UTF8.GetString(ea.Body.ToArray());
            try
            {
                var evt = JsonSerializer.Deserialize<AuctionEvent>(json);
                if (evt != null)
                {
                    await using var db = new MySqlConnection(connStr);
                    await db.ExecuteAsync(@"
                        INSERT INTO audit_logs (auction_id, event_type, bidder_name, amount, message, event_time)
                        VALUES (@AuctionId, @EventType, @BidderName, @Amount, @Message, @EventTime)", evt);
                    _logger.LogInformation("[AuditWorker] Đã ghi log: {Type} - Phiên #{Id}", evt.EventType, evt.AuctionId);
                }
                channel.BasicAck(ea.DeliveryTag, false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[AuditWorker] Lỗi ghi log sự kiện");
                channel.BasicNack(ea.DeliveryTag, false, true);
            }
        };

        channel.BasicConsume("audit_worker_queue", autoAck: false, consumer);
        _logger.LogInformation("[AuditWorker] Đang lắng nghe sự kiện từ RabbitMQ...");
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
