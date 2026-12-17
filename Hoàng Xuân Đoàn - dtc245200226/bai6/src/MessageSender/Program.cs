using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var count = args.Length > 0 && int.TryParse(args[0], out var parsed) ? parsed : 1;
var taskName = args.Length > 1 ? args[1] : "Cham bai";
var priority = args.Length > 2 && int.TryParse(args[2], out var parsedPriority)
    ? parsedPriority
    : 1;
priority = Math.Clamp(priority, 1, 3);

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var userName = Environment.GetEnvironmentVariable("RabbitMQ__UserName") ?? "guest";
var password = Environment.GetEnvironmentVariable("RabbitMQ__Password") ?? "guest";
var factory = new ConnectionFactory
{
    HostName = hostName,
    UserName = userName,
    Password = password
};
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

for (var i = 1; i <= count; i++)
{
    var message = new TaskMessage(
        $"TASK-{i:0000}",
        $"{taskName} {i}",
        priority,
        DateTimeOffset.UtcNow);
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

    Console.WriteLine($"Da gui {message.TaskId}: {message.TaskName}, uu tien {message.Priority}");
}

Console.WriteLine($"Xong. Da dua {count} cong viec vao '{QueueNames.TaskQueue}'.");
