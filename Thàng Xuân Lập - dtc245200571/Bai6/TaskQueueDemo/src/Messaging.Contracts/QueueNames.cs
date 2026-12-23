namespace Messaging.Contracts;

/// <summary>
/// Khai báo tên các hàng đợi RabbitMQ dùng chung giữa Producer và Consumer.
/// </summary>
public static class QueueNames
{
    public const string TaskQueue = "demo.task.queue";
}
