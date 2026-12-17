namespace Grading.Worker;

public sealed class GradingWorkerOptions
{
    public string HostName { get; set; } = "localhost";
    public string Name { get; set; } = "W1";
    public int DelaySeconds { get; set; } = 2;
}
