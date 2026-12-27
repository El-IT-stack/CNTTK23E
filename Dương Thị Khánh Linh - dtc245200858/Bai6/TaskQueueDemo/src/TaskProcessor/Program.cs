using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
var builder=Host.CreateApplicationBuilder(args);
var cfg=builder.Configuration;
builder.Services.AddSingleton<IConnection>(_ => new ConnectionFactory { HostName=cfg["RabbitMQ:HostName"] ?? "localhost", AutomaticRecoveryEnabled=true, NetworkRecoveryInterval=TimeSpan.FromSeconds(10) }.CreateConnectionAsync().GetAwaiter().GetResult());
builder.Services.AddHostedService<QueueWorker>();
await builder.Build().RunAsync();
