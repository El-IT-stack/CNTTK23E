namespace TaskProcessor;

public sealed class RabbitMqOptions
{
    public string HostName { get; set; } = "localhost";
}

public sealed class WorkerOptions
{
    public string Name { get; set; } = "TaskProcessor";
    public int DelaySeconds { get; set; } = 1;
    public ushort PrefetchCount { get; set; } = 1;
}
