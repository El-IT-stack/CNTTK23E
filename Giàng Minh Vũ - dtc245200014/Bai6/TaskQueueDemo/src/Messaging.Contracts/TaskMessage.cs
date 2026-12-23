namespace Messaging.Contracts;

/// <summary>Tên queue dùng chung giữa producer và consumer.</summary>
public static class QueueNames
{
    public const string TaskQueue = "demo.task.queue";
}

/// <summary>Payload JSON được trao đổi qua RabbitMQ.</summary>
public sealed record TaskMessage(string TaskId, string TaskName, int Priority, DateTimeOffset CreatedAt);
