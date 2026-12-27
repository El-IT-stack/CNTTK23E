namespace Tracking.Api.Contracts;

public sealed record ShipmentEventMessage(
    string TrackingCode,
    string SenderName,
    string RecipientName,
    string Status,
    string Location,
    string? Description,
    DateTimeOffset OccurredAt);
