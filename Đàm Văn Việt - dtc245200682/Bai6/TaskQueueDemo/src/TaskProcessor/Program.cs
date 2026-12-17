using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<IConnection>(_ => new ConnectionFactory {
 HostName=builder.Configuration["RabbitMQ:HostName"] ?? "localhost",
 AutomaticRecoveryEnabled=true, NetworkRecoveryInterval=TimeSpan.FromSeconds(10),
 RequestedConnectionTimeout=TimeSpan.FromSeconds(3)
}.CreateConnectionAsync("TaskProcessor").GetAwaiter().GetResult());
builder.Services.AddHostedService<QueueWorker>();
await builder.Build().RunAsync();
