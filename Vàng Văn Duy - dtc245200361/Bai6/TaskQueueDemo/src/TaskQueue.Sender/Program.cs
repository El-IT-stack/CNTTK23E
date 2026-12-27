using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using TaskQueue.Contracts;

var count = args.Length > 0 && int.TryParse(args[0], out var parsedCount) && parsedCount > 0
    ? parsedCount
    : 10;
var factory = new ConnectionFactory
{
    HostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost",
    Port = int.TryParse(Environment.GetEnvironmentVariable("RABBITMQ_PORT"), out var port) ? port : 5672,
    UserName = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "guest",
    Password = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? "guest",
    AutomaticRecoveryEnabled = true
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync("task-queue-demo", durable: true, exclusive: false, autoDelete: false);

for (var index = 1; index <= count; index++)
{
    var item = new WorkItem(Guid.NewGuid(), $"Task {index}", DateTimeOffset.UtcNow);
    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(item));
    var properties = new BasicProperties { Persistent = true, MessageId = item.MessageId.ToString() };
    await channel.BasicPublishAsync("", "task-queue-demo", mandatory: true, properties, body);
    Console.WriteLine($"Enqueued {item.MessageId}: {item.Text}");
}
