using RabbitMQ.Client;
using TaskProcessor;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.SingleLine = true);
var rabbitHost = builder.Configuration["RabbitMQ:HostName"] ?? "localhost";
var connectionFactory = new ConnectionFactory
{
    HostName = rabbitHost,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

var connection = await connectionFactory.CreateConnectionAsync();
builder.Services.AddSingleton<IConnection>(connection);
builder.Services.AddHostedService<QueueWorker>();

var host = builder.Build();
await host.RunAsync();
