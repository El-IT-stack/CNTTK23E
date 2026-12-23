using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName")
    ?? Environment.GetEnvironmentVariable("RabbitMq__HostName")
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

// Hỗ trợ gửi thông điệp JSON hỏng để kiểm thử nhánh nack(requeue: false) (Slide 40)
if (args.Length > 0 && args[0].Equals("hong", StringComparison.OrdinalIgnoreCase))
{
    var brokenJson = "{ day-khong-phai-json";
    var brokenBody = Encoding.UTF8.GetBytes(brokenJson);
    var props = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = "BROKEN-0001",
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: props,
        body: brokenBody);

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui thong diep hong ({brokenBody.Length} byte): {brokenJson}");
    return;
}

// Đối số dòng lệnh: [soLuong] [tenViec] [mucUuTien 1..3] (Slide 35, 40, 43-44)
var count = args.Length > 0 && int.TryParse(args[0], out var parsedCount) && parsedCount > 0
    ? parsedCount
    : 5;
var taskName = args.Length > 1 ? args[1] : "Cham bai";
var priority = args.Length > 2 && int.TryParse(args[2], out var parsedPriority)
    ? parsedPriority
    : 1;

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
