using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var factory = new ConnectionFactory
{
    HostName = "localhost"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

var taskName = args.Length > 0 ? args[0] : "Cham bai";
var count = args.Length > 1 && int.TryParse(args[1], out var c) ? c : 5;
var priority = args.Length > 2 && int.TryParse(args[2], out var p) ? Math.Clamp(p, 1, 3) : 1;

for (var i = 1; i <= count; i++)
{
    var message = new TaskMessage(
        TaskId: $"TASK-{i:0000}",
        TaskName: $"{taskName} {i}",
        Priority: priority,
        CreatedAt: DateTimeOffset.UtcNow);

    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));

    var properties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = message.TaskId,
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: properties,
        body: body);

    Console.WriteLine($"[Sent] {message.TaskId} - {message.TaskName} (uu tien {message.Priority})");
}