using RabbitMQ.Client;
using TaskProcessor;

var builder = Host.CreateApplicationBuilder(args);
var hostName = builder.Configuration["RabbitMQ:HostName"] ?? "localhost";
var userName = builder.Configuration["RabbitMQ:UserName"] ?? "guest";
var password = builder.Configuration["RabbitMQ:Password"] ?? "guest";

builder.Services.AddSingleton<IConnection>(_ =>
{
    var factory = new ConnectionFactory
    {
        HostName = hostName,
        UserName = userName,
        Password = password,
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
    };

    return factory.CreateConnectionAsync().GetAwaiter().GetResult();
});
builder.Services.AddHostedService<QueueWorker>();

await builder.Build().RunAsync();
