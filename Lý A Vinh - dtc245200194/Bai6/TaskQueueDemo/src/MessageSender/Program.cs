using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";

var factory = new ConnectionFactory { HostName = hostName };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

// Hỗ trợ gửi thông điệp hỏng để test nack(requeue: false)
if (args.Length > 0 && args[0].Equals("hong", StringComparison.OrdinalIgnoreCase))
{
    var badBody = Encoding.UTF8.GetBytes("{ day-khong-phai-json");
    var badProps = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = "BAD-0001",
        Persistent = true
    };
    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: badProps,
        body: badBody);

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui thong diep hong vao '{QueueNames.TaskQueue}'.");
    return;
}

var count = args.Length > 0 && int.TryParse(args[0], out var parsedCount) ? parsedCount : 5;
var taskName = args.Length > 1 ? args[1] : "Cham bai";
var priority = args.Length > 2 && int.TryParse(args[2], out var parsedPriority) ? parsedPriority : 1;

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

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui {message.TaskId}: {message.TaskName} (uu tien {message.Priority}, {body.Length} byte)");
}

Console.WriteLine($"Xong. Da dua {count} cong viec vao '{QueueNames.TaskQueue}' tai {hostName}. Khong cho ai xu ly!");
