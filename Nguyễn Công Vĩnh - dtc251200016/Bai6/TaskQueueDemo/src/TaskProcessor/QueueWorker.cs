using RabbitMQ.Client;

namespace TaskProcessor;

public sealed class QueueWorker(
    IConnection connection,
    IConfiguration configuration,
    ILogger<QueueWorker> logger) : BackgroundService
{
    private readonly string _name = configuration["Worker:Name"] ?? "W1";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("[{Worker}] Da ket noi RabbitMQ (IsOpen = {Open}). Chua nhan viec.",
            _name, connection.IsOpen);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}