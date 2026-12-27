namespace Messaging.Contracts;

public sealed record TaskMessage(
    Guid TaskId,
    string Title,
    int DurationMs,
    DateTimeOffset CreatedAtUtc);

public sealed class RabbitMqSettings
{
    public const string SectionName = "RabbitMq";

    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "/";
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string QueueName { get; set; } = "demo.task.queue";

    public static RabbitMqSettings FromValues(
        string? hostName,
        string? port,
        string? virtualHost,
        string? userName,
        string? password,
        string? queueName) => new()
    {
        HostName = string.IsNullOrWhiteSpace(hostName) ? "localhost" : hostName,
        Port = int.TryParse(port, out var p) && p > 0 ? p : 5672,
        VirtualHost = string.IsNullOrWhiteSpace(virtualHost) ? "/" : virtualHost,
        UserName = string.IsNullOrWhiteSpace(userName) ? "guest" : userName,
        Password = string.IsNullOrWhiteSpace(password) ? "guest" : password,
        QueueName = string.IsNullOrWhiteSpace(queueName) ? "demo.task.queue" : queueName
    };
}
