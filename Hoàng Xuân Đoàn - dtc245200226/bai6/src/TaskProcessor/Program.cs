using RabbitMQ.Client;
using TaskProcessor;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<IConnection>(_ =>
{
    var hostName = builder.Configuration["RabbitMQ:HostName"] ?? "localhost";
    var factory = new ConnectionFactory
    {
        HostName = hostName,
        UserName = builder.Configuration["RabbitMQ:UserName"] ?? "guest",
        Password = builder.Configuration["RabbitMQ:Password"] ?? "guest",
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
    };
    return factory.CreateConnectionAsync("TaskProcessor").GetAwaiter().GetResult();
});
builder.Services.AddHostedService<QueueWorker>();

var host = builder.Build();
host.Run();
