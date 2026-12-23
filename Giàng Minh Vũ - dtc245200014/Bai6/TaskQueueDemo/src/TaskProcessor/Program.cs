using RabbitMQ.Client;
using TaskProcessor;

var builder = Host.CreateApplicationBuilder(args);
var rabbit = builder.Configuration.GetSection("RabbitMQ");
var connectionFactory = new ConnectionFactory
{
    HostName = rabbit["HostName"] ?? "localhost",
    Port = int.TryParse(rabbit["Port"], out var configuredPort) ? configuredPort : 5673,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

// RabbitMQ.Client 7 chỉ có API async; tạo connection singleton một lần khi host khởi động.
builder.Services.AddSingleton<IConnection>(_ =>
    connectionFactory.CreateConnectionAsync().GetAwaiter().GetResult());
builder.Services.AddHostedService<QueueWorker>();

await builder.Build().RunAsync();

