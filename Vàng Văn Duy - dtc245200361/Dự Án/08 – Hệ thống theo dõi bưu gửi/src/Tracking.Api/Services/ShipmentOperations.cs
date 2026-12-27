using System.Text.Json;
using Tracking.Api.Contracts;
using Tracking.Api.Data;
using Tracking.Api.Models;

namespace Tracking.Api.Services;

public static class ShipmentOperations
{
    public static void AddHistoryAndOutbox(
        TrackingDbContext database,
        Shipment shipment,
        string status,
        string location,
        string? description,
        DateTimeOffset occurredAt)
    {
        shipment.History.Add(new ShipmentHistory
        {
            TrackingCode = shipment.TrackingCode,
            Status = status,
            Location = location,
            Description = description,
            OccurredAt = occurredAt,
            Shipment = shipment
        });

        var message = new ShipmentEventMessage(
            shipment.TrackingCode,
            shipment.SenderName,
            shipment.RecipientName,
            status,
            location,
            description,
            occurredAt);
        database.OutboxMessages.Add(new OutboxMessage
        {
            Payload = JsonSerializer.Serialize(message),
            CreatedAt = occurredAt
        });
    }
}
