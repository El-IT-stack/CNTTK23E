using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName")
               ?? "localhost";

var factory = new ConnectionFactory { HostName = hostName };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

var taskName = "Cham bai";
var count = 5;
var priority = 1;

if (args.Length > 0 && args[0].Equals("hong", StringComparison.OrdinalIgnoreCase))
{
    var badBody = Encoding.UTF8.GetBytes("{ day-khong-phai-json");
    var badProps = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = "TASK-HONG",
        Persistent = true
    };
    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: badProps,
        body: badBody);
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui thong diep hong vao '{QueueNames.TaskQueue}' ({badBody.Length} byte).");
    return;
}

if (args.Length > 0 && int.TryParse(args[0], out var parsedCount))
{
    count = parsedCount;
    taskName = args.Length > 1 ? args[1] : "Cham bai";
    priority = args.Length > 2 && int.TryParse(args[2], out var p) ? p : 1;
}
else
{
    taskName = args.Length > 0 ? args[0] : "Cham bai";
    count = args.Length > 1 && int.TryParse(args[1], out var n) ? n : 5;
    priority = args.Length > 2 && int.TryParse(args[2], out var p) ? p : 1;
}

for (int i = 1; i <= count; i++)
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