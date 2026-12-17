namespace Messaging.Contracts;

/// <summary>
/// Hợp đồng thông điệp công việc gửi qua hàng đợi RabbitMQ.
/// </summary>
public sealed record TaskMessage(
    string TaskId,
    string Description,
    int Priority = 1,
    DateTimeOffset CreatedAt = default,
    bool SimulateTransientError = false);
