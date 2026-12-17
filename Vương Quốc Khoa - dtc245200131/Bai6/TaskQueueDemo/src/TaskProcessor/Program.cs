using RabbitMQ.Client;
using TaskProcessor;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton<IConnection>(_ =>
{
    var factory = new ConnectionFactory
    {
        HostName = builder.Configuration["RabbitMQ:HostName"] ?? "localhost",
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
    };

    var workerName = builder.Configuration["Worker:Name"] ?? "W1";
    return factory.CreateConnectionAsync($"TaskProcessor-{workerName}").GetAwaiter().GetResult();
});

builder.Services.AddHostedService<QueueWorker>();
builder.Build().Run();
