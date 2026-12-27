using Messaging.Contracts;
using RabbitMQ.Client;
using TaskProcessor;

var builder = Host.CreateApplicationBuilder(args);
var hostName = builder.Configuration["RabbitMQ:HostName"] ?? "localhost";
var factory = new ConnectionFactory { HostName = hostName, AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10) };
builder.Services.AddSingleton<IConnection>(sp => factory.CreateConnectionAsync(
    sp.GetRequiredService<IHostEnvironment>().ApplicationName).GetAwaiter().GetResult());
builder.Services.AddHostedService<QueueWorker>();
await builder.Build().RunAsync();
