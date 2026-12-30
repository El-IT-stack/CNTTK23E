using System.Text;
using RabbitMQ.Client;
using TaskProcessor;

Console.OutputEncoding = Encoding.UTF8;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton<IConnection>(_ =>
{
    var hostName = builder.Configuration["RabbitMQ:HostName"] ?? "localhost";
    var workerName = builder.Configuration["Worker:Name"] ?? "W1";
    var factory = new ConnectionFactory
    {
        HostName = hostName,
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
    };
    return factory.CreateConnectionAsync($"TaskProcessor-{workerName}").GetAwaiter().GetResult();
});

builder.Services.AddHostedService<QueueWorker>();

var host = builder.Build();
host.Run();
