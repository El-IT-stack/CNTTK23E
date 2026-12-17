namespace TaskQueue.Contracts;

public sealed record WorkItem(Guid MessageId, string Text, DateTimeOffset CreatedAt);
