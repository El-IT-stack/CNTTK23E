using EduSubmit.Contracts;
using RabbitMQ.Client;
using Grading.Worker;

var builder = Host.CreateApplicationBuilder(args);
var hostName = builder.Configuration["RabbitMQ:HostName"] ??
    Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";

builder.Services.AddSingleton<IConnection>(_ =>
{
    var factory = new ConnectionFactory
    {
        HostName = hostName,
        UserName = builder.Configuration["RabbitMQ:UserName"] ?? "guest",
        Password = builder.Configuration["RabbitMQ:Password"] ?? "guest",
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
    };

    return factory.CreateConnectionAsync().GetAwaiter().GetResult();
});
builder.Services.AddHostedService<GradingQueueWorker>();

await builder.Build().RunAsync();
