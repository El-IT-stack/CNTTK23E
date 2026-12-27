namespace Tracking.Api.Contracts;

public sealed record ShipmentResponse(
    string TrackingCode,
    string SenderName,
    string RecipientName,
    string Origin,
    string Destination,
    string CurrentLocation,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ShipmentHistoryResponse(
    string TrackingCode,
    string Status,
    string Location,
    string? Description,
    DateTimeOffset OccurredAt);
