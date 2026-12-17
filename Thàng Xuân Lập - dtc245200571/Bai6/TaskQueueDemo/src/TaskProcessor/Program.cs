using System.Text;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using TaskProcessor;

Console.OutputEncoding = Encoding.UTF8;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<RabbitMqOptions>(
    builder.Configuration.GetSection(RabbitMqOptions.SectionName));
builder.Services.Configure<WorkerOptions>(
    builder.Configuration.GetSection(WorkerOptions.SectionName));

builder.Services.AddSingleton<IConnection>(sp =>
{
    var rabbitOptions = sp.GetRequiredService<IOptions<RabbitMqOptions>>().Value;
    var workerOptions = sp.GetRequiredService<IOptions<WorkerOptions>>().Value;

    var hostName = string.IsNullOrWhiteSpace(rabbitOptions.HostName)
        ? "localhost"
        : rabbitOptions.HostName;

    var workerName = string.IsNullOrWhiteSpace(workerOptions.Name)
        ? "W1"
        : workerOptions.Name;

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
