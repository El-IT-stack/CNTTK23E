using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Notification.Service.Contracts;
using Notification.Service.Hubs;

namespace Notification.Service.Services;

public sealed class RabbitMqNotificationService(
    IHubContext<ShipmentNotificationsHub> hubContext,
    IConfiguration configuration,
    ILogger<RabbitMqNotificationService> logger) : BackgroundService
{
    private const string ExchangeName = "shipment.events";
    private const string QueueName = "shipment.notifications";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var rabbitMqUri = configuration["RabbitMQ:Uri"] ?? "amqp://guest:guest@localhost:5672/";
        var factory = new ConnectionFactory
        {
            Uri = new Uri(rabbitMqUri),
            DispatchConsumersAsync = true
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var connection = factory.CreateConnection();
                using var channel = connection.CreateModel();
                channel.ExchangeDeclare(ExchangeName, ExchangeType.Fanout, durable: true);
                channel.QueueDeclare(QueueName, durable: true, exclusive: false, autoDelete: false);
                channel.QueueBind(QueueName, ExchangeName, routingKey: "");
                channel.BasicQos(0, 1, global: false);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.Received += async (_, delivery) =>
                    await ForwardNotificationAsync(channel, delivery, stoppingToken);

                channel.BasicConsume(QueueName, autoAck: false, consumer);
                logger.LogInformation("Notification service connected and listening on RabbitMQ.");
                await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "RabbitMQ consumer unavailable; reconnecting shortly.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ForwardNotificationAsync(
        IModel channel,
        BasicDeliverEventArgs delivery,
        CancellationToken cancellationToken)
    {
        try
        {
            var message = JsonSerializer.Deserialize<ShipmentEventMessage>(delivery.Body.Span)
                ?? throw new JsonException("Shipment event payload was empty.");

            await hubContext.Clients
                .Group(message.TrackingCode)
                .SendAsync("ShipmentUpdated", message, cancellationToken);
            channel.BasicAck(delivery.DeliveryTag, multiple: false);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not deliver shipment event; RabbitMQ will retry it.");
            if (channel.IsOpen)
            {
                channel.BasicNack(delivery.DeliveryTag, multiple: false, requeue: true);
            }
        }
    }
}
