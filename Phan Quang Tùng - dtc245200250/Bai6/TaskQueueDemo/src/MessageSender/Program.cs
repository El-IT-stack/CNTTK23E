using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var queueName = Environment.GetEnvironmentVariable("QUEUE_NAME") ?? QueueNames.TaskQueue;
var durable = !string.Equals(Environment.GetEnvironmentVariable("QUEUE_DURABLE"), "false", StringComparison.OrdinalIgnoreCase);

var factory = new ConnectionFactory
{
    HostName = hostName
};

await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: queueName,
    durable: durable,
    exclusive: false,
    autoDelete: false,
    arguments: null);

if (args.Length > 0 && string.Equals(args[0], "hong", StringComparison.OrdinalIgnoreCase))
{
    var brokenBody = Encoding.UTF8.GetBytes("{ day-khong-phai-json");
    var brokenProps = new BasicProperties
    {
        ContentType = "application/json",
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: queueName,
        mandatory: false,
        basicProperties: brokenProps,
        body: brokenBody);

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui thong diep hong ({brokenBody.Length} byte) vao hang doi '{queueName}'.");
    return;
}

var count = args.Length > 0 && int.TryParse(args[0], out var parsedCount) ? parsedCount : 5;
var taskName = args.Length > 1 ? args[1] : "Cham bai";
var priority = args.Length > 2 && int.TryParse(args[2], out var parsedPriority) ? parsedPriority : 1;

for (var i = 1; i <= count; i++)
{
    var message = new TaskMessage(
        TaskId: $"TASK-{i:D4}",
        TaskName: taskName,
        Priority: priority,
        CreatedAt: DateTimeOffset.UtcNow);

    var json = JsonSerializer.Serialize(message);
    var body = Encoding.UTF8.GetBytes(json);

    var props = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = message.TaskId,
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: queueName,
        mandatory: false,
        basicProperties: props,
        body: body);

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui {message.TaskId}: {message.TaskName} (priority={message.Priority}, {body.Length} byte)");
}

Console.WriteLine($"Hoan tat: da gui {count} viec vao hang doi '{queueName}'.");
