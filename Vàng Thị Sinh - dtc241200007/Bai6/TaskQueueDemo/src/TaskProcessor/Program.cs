using RabbitMQ.Client;
using TaskProcessor;

var builder = Host.CreateApplicationBuilder(args);

// Mã nguồn 6.8 & 6.9: Connection singleton, tự phục hồi kết nối
builder.Services.AddSingleton<IConnection>(_ =>
{
    var workerName = builder.Configuration["Worker:Name"] ?? "W1";
    var factory = new ConnectionFactory
    {
        HostName = builder.Configuration["RabbitMQ:HostName"] ?? "localhost",
        AutomaticRecoveryEnabled = true, // 6.9
        NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
    };

    return factory.CreateConnectionAsync($"TaskProcessor-{workerName}").GetAwaiter().GetResult();
});

builder.Services.AddHostedService<QueueWorker>();

builder.Build().Run();
