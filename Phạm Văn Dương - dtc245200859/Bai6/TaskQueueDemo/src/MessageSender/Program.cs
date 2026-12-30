using System.Text.Json;
using RabbitMQ.Client;

const string queueName = "task_queue";
var taskCount = args.Length > 0 && int.TryParse(args[0], out var count) && count > 0
    ? count
    : 5;

var factory = new ConnectionFactory
{
    HostName = "localhost",
    UserName = "guest",
    Password = "guest",
    AutomaticRecoveryEnabled = true
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: queueName,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

var properties = new BasicProperties
{
    Persistent = true,
    ContentType = "application/json"
};

Console.WriteLine($"[MessageSender] gui {taskCount} JSON vao queue {queueName}");

for (var index = 1; index <= taskCount; index++)
{
    var message = new TaskMessage(
        Guid.NewGuid(),
        $"task-{index}",
        500 + (index % 3) * 500,
        DateTimeOffset.UtcNow);

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: queueName,
        mandatory: false,
        basicProperties: properties,
        body: JsonSerializer.SerializeToUtf8Bytes(message));

    Console.WriteLine(
        $"[MessageSender] da gui {message.Name} ({message.DurationMs} ms), JSON persistent=true");
}

Console.WriteLine("[MessageSender] hoan tat.");
