using Booking.Contracts.Messaging;
using MySqlConnector;
using Queue.Worker.Workers;

var builder = WebApplication.CreateBuilder(args);

var healthPort = builder.Configuration.GetValue<int>("Ports:Health", 5203);
builder.WebHost.UseUrls($"http://+:{healthPort}");

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection(RabbitMqOptions.SectionName));
builder.Services.AddSingleton<WorkerRuntimeState>();
builder.Services.AddHostedService<IssueQueueNumberWorker>();

var app = builder.Build();

app.MapGet("/health", (WorkerRuntimeState s) => Results.Ok(new
{
    service = "Queue.Worker",
    status = "Healthy",
    rabbitMqConnected = s.RabbitMqConnected,
    processedCount = s.ProcessedCount,
    failedCount = s.FailedCount,
    lastMessageAt = s.LastMessageAt
}));

app.MapGet("/health/ready", async (IConfiguration config, WorkerRuntimeState s, CancellationToken ct) =>
{
    try
    {
        await using var conn = new MySqlConnection(config.GetConnectionString("DefaultConnection"));
        await conn.OpenAsync(ct);
        var ready = s.RabbitMqConnected;
        return Results.Json(
            new
            {
                service = "Queue.Worker",
                status = ready ? "Ready" : "Degraded",
                database = "Connected",
                rabbitMq = ready ? "Connected" : "Disconnected",
                lastError = s.LastError
            },
            statusCode: ready ? 200 : 503);
    }
    catch (Exception ex)
    {
        return Results.Json(new { service = "Queue.Worker", status = "Unhealthy", error = ex.Message }, statusCode: 503);
    }
});

app.Run();
