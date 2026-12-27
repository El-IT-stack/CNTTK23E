namespace Tracking.Api.Models;

public sealed class UserAccount
{
    public int Id { get; set; }
    public required string Email { get; set; }
    public required string DisplayName { get; set; }
    public required string Role { get; set; }
    public required string PasswordHash { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public List<Shipment> SentShipments { get; set; } = [];
    public List<Shipment> ReceivedShipments { get; set; } = [];
}
