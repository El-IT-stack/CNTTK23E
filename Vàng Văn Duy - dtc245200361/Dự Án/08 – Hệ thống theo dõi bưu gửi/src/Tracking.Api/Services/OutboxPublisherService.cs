using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;
using Tracking.Api.Data;
using Tracking.Api.Models;

namespace Tracking.Api.Services;

public sealed class OutboxPublisherService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<OutboxPublisherService> logger) : BackgroundService
{
    private const string ExchangeName = "shipment.events";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var rabbitMqUri = configuration["RabbitMQ:Uri"] ?? "amqp://guest:guest@localhost:5672/";
        var factory = new ConnectionFactory { Uri = new Uri(rabbitMqUri) };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var connection = factory.CreateConnection();
                using var channel = connection.CreateModel();
                channel.ExchangeDeclare(ExchangeName, ExchangeType.Fanout, durable: true);
                channel.ConfirmSelect();

                logger.LogInformation("Connected to RabbitMQ; publishing shipment events.");
                await PublishPendingMessagesAsync(channel, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "RabbitMQ publisher unavailable; outbox events will be retried.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task PublishPendingMessagesAsync(IModel channel, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<TrackingDbContext>();
            var messages = await database.OutboxMessages
                .Where(message => message.PublishedAt == null)
                .OrderBy(message => message.Id)
                .Take(25)
                .ToListAsync(cancellationToken);

            if (messages.Count == 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
                continue;
            }

            foreach (var message in messages)
            {
                var properties = channel.CreateBasicProperties();
                properties.Persistent = true;
                properties.MessageId = message.Id.ToString();

                channel.BasicPublish(ExchangeName, routingKey: "", mandatory: false, properties, body: System.Text.Encoding.UTF8.GetBytes(message.Payload));
                channel.WaitForConfirmsOrDie(TimeSpan.FromSeconds(5));

                message.PublishedAt = DateTimeOffset.UtcNow;
                await database.SaveChangesAsync(cancellationToken);
            }
        }
    }
}
