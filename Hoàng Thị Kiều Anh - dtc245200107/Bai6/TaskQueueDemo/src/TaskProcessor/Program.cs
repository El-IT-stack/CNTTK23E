using RabbitMQ.Client;
using TaskProcessor;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;

var builder = Host.CreateApplicationBuilder(args);
var hostName = builder.Configuration["RabbitMQ:HostName"] ?? "localhost";

builder.Services.AddSingleton<IConnection>(_ =>
{
    var factory = new ConnectionFactory
    {
        HostName = hostName,
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
    };

    return factory.CreateConnectionAsync("TaskProcessor").GetAwaiter().GetResult();
});

builder.Services.AddHostedService<QueueWorker>();
await builder.Build().RunAsync();
