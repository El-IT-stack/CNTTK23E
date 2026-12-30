using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

// Mã nguồn 6.7: đọc địa chỉ RabbitMQ từ biến môi trường (mặc định localhost)
var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName")
    ?? "localhost";

// Mã nguồn 6.1: mở 1 connection TCP và 1 channel logic
var factory = new ConnectionFactory { HostName = hostName };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync();

// Mã nguồn 6.2: khai báo hàng đợi bền vững (idempotent)
await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

// Ca kiểm thử gửi thông điệp hỏng (không phải JSON hợp lệ)
if (args.Length > 0 && args[0].Equals("hong", StringComparison.OrdinalIgnoreCase))
{
    const string brokenJson = "{ day-khong-phai-json";
    var brokenBody = Encoding.UTF8.GetBytes(brokenJson);
    var brokenProperties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = "BROKEN-0001",
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: brokenProperties,
        body: brokenBody);

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui thong diep hong: {brokenJson} ({brokenBody.Length} byte)");
    Console.WriteLine($"Xong. Da dua 1 thong diep hong vao '{QueueNames.TaskQueue}' tai {hostName}.");
    return;
}

// Tham số dòng lệnh: [soLuong] [tenCongViec] [mucUuTien 1-3]
var count = args.Length > 0 && int.TryParse(args[0], out var parsedCount) && parsedCount > 0
    ? parsedCount
    : 5;
var taskName = args.Length > 1 ? args[1] : "Cham bai";
var priority = args.Length > 2 && int.TryParse(args[2], out var parsedPriority)
    ? Math.Clamp(parsedPriority, 1, 3)
    : 1;

// Mã nguồn 6.4: tuần tự hóa đối tượng C# -> JSON -> UTF-8 byte và publish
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

    var priorityNote = priority > 1 ? $" (uu tien {priority})" : string.Empty;
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui {message.TaskId}: {message.TaskName}{priorityNote} ({body.Length} byte)");
}

Console.WriteLine($"Xong. Da dua {count} cong viec vao '{QueueNames.TaskQueue}' tai {hostName}. Khong cho ai xu ly!");
