namespace TaskQueueDemo.Contracts;

public sealed record WorkItem(Guid Id, string Text, DateTimeOffset CreatedAtUtc);
