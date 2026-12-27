namespace Messaging.Contracts;

public record TaskMessage(
    string TaskId,
    string TaskName,
    int Priority,
    DateTimeOffset CreatedAt
);
