namespace Tracking.Api.Models;

public sealed class OutboxMessage
{
    public long Id { get; set; }
    public required string Payload { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
}
