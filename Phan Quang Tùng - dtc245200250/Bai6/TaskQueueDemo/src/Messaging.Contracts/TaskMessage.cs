namespace Messaging.Contracts;

public static class QueueNames
{
    public const string TaskQueue = "demo.task.queue";
}

public record TaskMessage(
    string TaskId,
    string TaskName,
    int Priority,
    DateTimeOffset CreatedAt);
