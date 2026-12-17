using Microsoft.Extensions.Logging.Console;
using RabbitMQ.Client;
using TaskProcessor;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.TimestampFormat = "[HH:mm:ss] ";
});

builder.Services.AddSingleton<IConnection>(_ =>
{
    var hostName = builder.Configuration["RabbitMQ:HostName"] ?? "localhost";
    var factory = new ConnectionFactory
    {
        HostName = hostName,
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
    };
    return factory.CreateConnectionAsync($"TaskProcessor-{builder.Configuration["Worker:Name"] ?? "W1"}")
        .GetAwaiter()
        .GetResult();
});

builder.Services.AddHostedService<QueueWorker>();

var host = builder.Build();
host.Run();
