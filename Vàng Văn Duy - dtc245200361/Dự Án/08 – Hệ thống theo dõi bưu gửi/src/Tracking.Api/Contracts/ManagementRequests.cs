namespace Tracking.Api.Contracts;

public sealed record AdminSetupRequest(string DisplayName, string Email, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record CreateAccountRequest(string DisplayName, string Email, string Password, string Role);
public sealed record UpdateAccountRequest(string DisplayName, string Role, bool IsActive, string? Password);
public sealed record CreateManagedShipmentRequest(int? SenderId, int RecipientId, string Origin, string Destination);
public sealed record AddShipmentEventRequest(string Status, string Location, string? Description, DateTimeOffset? OccurredAt);
