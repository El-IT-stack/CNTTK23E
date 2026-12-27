namespace TaskProcessor;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMQ";
    public string HostName { get; set; } = "localhost";
}

public sealed class WorkerOptions
{
    public const string SectionName = "Worker";
    public string Name { get; set; } = "Worker-1";
    public int DelaySeconds { get; set; } = 2;
    public ushort PrefetchCount { get; set; } = 1;
}
