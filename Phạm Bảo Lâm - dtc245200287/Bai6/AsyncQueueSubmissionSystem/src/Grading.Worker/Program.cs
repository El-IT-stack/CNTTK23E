using Grading.Worker;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.Configure<GradingWorkerOptions>(options =>
{
    options.HostName = Environment.GetEnvironmentVariable("RabbitMq_HostName") ?? "localhost";
    options.Name = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
    options.DelaySeconds = int.TryParse(
        Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"),
        out var seconds) && seconds >= 0
        ? seconds
        : 2;
});
builder.Services.AddSingleton<IConnection>(serviceProvider =>
{
    var options = serviceProvider.GetRequiredService<IOptions<GradingWorkerOptions>>().Value;
    return new ConnectionFactory { HostName = options.HostName }
        .CreateConnectionAsync()
        .GetAwaiter()
        .GetResult();
});
builder.Services.AddHostedService<GradingQueueWorker>();

await builder.Build().RunAsync();
