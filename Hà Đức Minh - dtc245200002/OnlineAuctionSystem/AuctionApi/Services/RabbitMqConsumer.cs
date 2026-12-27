using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

public class RabbitMqConsumer : BackgroundService
{
    private readonly IHubContext<AuctionHub> _hub;
    private readonly IConfiguration _config;
    private readonly ILogger<RabbitMqConsumer> _logger;

    public RabbitMqConsumer(IHubContext<AuctionHub> hub, IConfiguration config, ILogger<RabbitMqConsumer> logger)
    {
        _hub = hub;
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hostName = _config["RabbitMQ:HostName"] ?? "localhost";
        var factory = new ConnectionFactory { HostName = hostName };
        using var conn = factory.CreateConnection();
        using var channel = conn.CreateModel();

        channel.ExchangeDeclare("auction_events", ExchangeType.Fanout, durable: true);
        channel.QueueDeclare("signalr_hub_queue", durable: true, exclusive: false, autoDelete: false);
        channel.QueueBind("signalr_hub_queue", "auction_events", "");

        var consumer = new EventingBasicConsumer(channel);
        consumer.Received += async (_, ea) =>
        {
            var json = Encoding.UTF8.GetString(ea.Body.ToArray());
            using var doc = JsonDocument.Parse(json);
            int auctionId = doc.RootElement.GetProperty("AuctionId").GetInt32();
            string eventType = doc.RootElement.GetProperty("EventType").GetString() ?? "";

            await _hub.Clients.Group($"auction-{auctionId}")
                .SendAsync(eventType, json, stoppingToken);

            _logger.LogInformation("[SignalR Hub] Phát sự kiện {Type} tới group auction-{Id}", eventType, auctionId);
            channel.BasicAck(ea.DeliveryTag, false);
        };

        channel.BasicConsume("signalr_hub_queue", autoAck: false, consumer);
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
