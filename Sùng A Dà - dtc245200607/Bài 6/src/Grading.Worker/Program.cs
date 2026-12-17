using EduSubmit.Contracts;
using RabbitMQ.Client;
using Grading.Worker;

var builder = Host.CreateApplicationBuilder(args);
var hostName = Environment.GetEnvironmentVariable("RabbitMq__HostName")
    ?? builder.Configuration["RabbitMq:HostName"] ?? "localhost";
var factory = new ConnectionFactory { HostName = hostName, AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10) };
builder.Services.AddSingleton<IConnection>(sp => factory.CreateConnectionAsync("Grading.Worker").GetAwaiter().GetResult());
builder.Services.AddHostedService<GradingQueueWorker>();
await builder.Build().RunAsync();
