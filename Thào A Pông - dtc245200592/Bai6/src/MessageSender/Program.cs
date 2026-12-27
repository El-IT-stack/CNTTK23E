using System.Text.Json;
using RabbitMQ.Client;

const string queueName = "demo.task.queue";
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var count = args.Length > 0 && int.TryParse(args[0], out var parsedCount) ? Math.Clamp(parsedCount, 1, 100) : 3;
var taskName = args.Length > 1 ? args[1] : "Bai tap RabbitMQ";
var delaySeconds = args.Length > 2 && int.TryParse(args[2], out var parsedDelay) ? Math.Clamp(parsedDelay, 0, 120) : 2;

var factory = new ConnectionFactory { HostName = hostName };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(queueName, durable: true, exclusive: false, autoDelete: false);
Console.WriteLine($"MessageSender connected. Queue: {queueName}");

for (var index = 1; index <= count; index++)
{
    var message = new TaskMessage($"TASK-{Guid.NewGuid():N}"[..13], taskName, delaySeconds, DateTimeOffset.UtcNow);
    var body = JsonSerializer.SerializeToUtf8Bytes(message, jsonOptions);
    var properties = new BasicProperties { Persistent = true, MessageId = message.TaskId, ContentType = "application/json" };
    await channel.BasicPublishAsync("", queueName, mandatory: true, basicProperties: properties, body: body);
    Console.WriteLine($"Sent {message.TaskId}");
}

Console.WriteLine($"Queued {count} task(s).");

sealed record TaskMessage(string TaskId, string TaskName, int DelaySeconds, DateTimeOffset CreatedAt);
