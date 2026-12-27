namespace Tracking.Api.Models;

public sealed class Shipment
{
    public int Id { get; set; }
    public required string TrackingCode { get; set; }
    public required string SenderName { get; set; }
    public required string RecipientName { get; set; }
    public required string Origin { get; set; }
    public required string Destination { get; set; }
    public required string CurrentLocation { get; set; }
    public required string Status { get; set; }
    public int? SenderUserId { get; set; }
    public UserAccount? SenderUser { get; set; }
    public int? RecipientUserId { get; set; }
    public UserAccount? RecipientUser { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<ShipmentHistory> History { get; set; } = [];
}
