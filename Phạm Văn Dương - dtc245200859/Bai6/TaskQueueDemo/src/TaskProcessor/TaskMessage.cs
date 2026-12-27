public sealed record TaskMessage(
    Guid Id,
    string Name,
    int DurationMs,
    DateTimeOffset CreatedAt);
