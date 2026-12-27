namespace Tracking.Api.Models;

public sealed class ShipmentHistory
{
    public long Id { get; set; }
    public required string TrackingCode { get; set; }
    public required string Status { get; set; }
    public required string Location { get; set; }
    public string? Description { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public int ShipmentId { get; set; }
    public Shipment Shipment { get; set; } = null!;
}
