using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";

var factory = new ConnectionFactory
{
    HostName = hostName
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

// Ca pha thu: gui 1 tin nhan JSON hong ("dotnet run --project src/MessageSender -- hong")
if (args.Length > 0 && args[0].Equals("hong", StringComparison.OrdinalIgnoreCase))
{
    var brokenJson = "{ khong phai json hop le";
    var brokenBody = Encoding.UTF8.GetBytes(brokenJson);
    var brokenProps = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = $"BAD-{Guid.NewGuid().ToString("N")[..6]}",
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: brokenProps,
        body: brokenBody);

    Console.WriteLine($"[Sender] Da gui tin nhan JSON hong ({brokenProps.MessageId}) vao hang doi '{QueueNames.TaskQueue}'.");
    return;
}

// Cu phap:
//   dotnet run --project src/MessageSender -- <soLuong> [tenCongViec] [doUuTien 1..3]
// Vi du:
//   dotnet run --project src/MessageSender -- 5
//   dotnet run --project src/MessageSender -- 1 tam-thoi
//   dotnet run --project src/MessageSender -- 3 gap 3
var count = args.Length > 0 && int.TryParse(args[0], out var parsedCount) && parsedCount > 0
    ? parsedCount
    : 5;

var taskPrefix = args.Length > 1 && !string.IsNullOrWhiteSpace(args[1])
    ? args[1].Trim()
    : "xu-ly-du-lieu";

var priority = args.Length > 2 && int.TryParse(args[2], out var parsedPriority)
    ? Math.Clamp(parsedPriority, 1, 3)
    : 1;

for (var i = 1; i <= count; i++)
{
    var task = new TaskMessage(
        TaskId: $"T-{DateTimeOffset.UtcNow:HHmmss}-{i:00}",
        TaskName: $"{taskPrefix}-{i}",
        Priority: priority,
        CreatedAt: DateTimeOffset.UtcNow);

    var json = JsonSerializer.Serialize(task);
    var body = Encoding.UTF8.GetBytes(json);

    var props = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = task.TaskId,
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: props,
        body: body);

    Console.WriteLine($"[Sender] Da gui {task.TaskId} | {task.TaskName} | uu tien {task.Priority}");
}

Console.WriteLine($"[Sender] Hoan tat gui {count} tin nhan vao '{QueueNames.TaskQueue}' (host={hostName}).");
