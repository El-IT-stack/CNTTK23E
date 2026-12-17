namespace TaskProcessor;

/// <summary>
/// Cấu hình kết nối tới RabbitMQ Broker.
/// </summary>
public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMQ";

    public string HostName { get; set; } = "localhost";
}

/// <summary>
/// Cấu hình hoạt động của Worker xử lý nền.
/// </summary>
public sealed class WorkerOptions
{
    public const string SectionName = "Worker";

    public string Name { get; set; } = "W1";

    public int DelaySeconds { get; set; } = 2;

    public ushort PrefetchCount { get; set; } = 1;
}
