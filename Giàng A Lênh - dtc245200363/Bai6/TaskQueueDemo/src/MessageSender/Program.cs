using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var options = ParseArguments(args);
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

if (options.SendMalformedJson)
{
    var malformedBody = Encoding.UTF8.GetBytes("{ day-khong-phai-json");
    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: new BasicProperties
        {
            ContentType = "application/json",
            MessageId = $"INVALID-{Guid.NewGuid():N}",
            Persistent = true
        },
        body: malformedBody);

    Console.WriteLine($"Da gui JSON hong vao '{QueueNames.TaskQueue}'.");
    return;
}

for (var i = 1; i <= options.Count; i++)
{
    var message = new TaskMessage(
        TaskId: $"TASK-{Guid.NewGuid():N}"[..14].ToUpperInvariant(),
        TaskName: $"{options.TaskName} {i}",
        Priority: options.Priority,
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

    Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss.fff}] Da gui {message.TaskId}: {message.TaskName} (priority={message.Priority}, {body.Length} byte)");
}

Console.WriteLine($"Xong. Da dua {options.Count} cong viec vao '{QueueNames.TaskQueue}' tai {hostName}.");

static SenderOptions ParseArguments(string[] arguments)
{
    if (arguments.Length > 0 && arguments[0].Equals("hong", StringComparison.OrdinalIgnoreCase))
        return new SenderOptions(0, "hong", 1, SendMalformedJson: true);

    var count = arguments.Length > 0 && int.TryParse(arguments[0], out var parsedCount) ? parsedCount : 5;
    var taskName = arguments.Length > 1 ? arguments[1] : "Cham bai";
    var priority = arguments.Length > 2 && int.TryParse(arguments[2], out var parsedPriority) ? parsedPriority : 1;

    if (count < 1)
        throw new ArgumentOutOfRangeException(nameof(arguments), "So luong cong viec phai lon hon 0.");
    if (priority is < 1 or > 3)
        throw new ArgumentOutOfRangeException(nameof(arguments), "Priority chi nhan gia tri 1, 2 hoac 3.");

    return new SenderOptions(count, taskName, priority, SendMalformedJson: false);
}

sealed record SenderOptions(int Count, string TaskName, int Priority, bool SendMalformedJson);
