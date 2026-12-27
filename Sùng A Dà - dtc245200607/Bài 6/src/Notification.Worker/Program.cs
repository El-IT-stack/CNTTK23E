using EduSubmit.Contracts;
using Notification.Worker;
using RabbitMQ.Client;

var builder = Host.CreateApplicationBuilder(args);
var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName")
    ?? builder.Configuration["RabbitMq:HostName"] ?? "localhost";
var factory = new ConnectionFactory { HostName = hostName, AutomaticRecoveryEnabled = true };
builder.Services.AddSingleton<IConnection>(sp => factory.CreateConnectionAsync("Notification.Worker").GetAwaiter().GetResult());
builder.Services.AddHostedService<QueueWorker>();
await builder.Build().RunAsync();
