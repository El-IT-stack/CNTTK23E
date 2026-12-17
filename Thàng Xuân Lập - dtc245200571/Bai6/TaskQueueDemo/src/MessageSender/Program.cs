using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

Console.OutputEncoding = Encoding.UTF8;

string? cliHostName = null;
var positionalArgs = new List<string>();
foreach (var arg in args)
{
    if (arg.StartsWith("--RabbitMQ:HostName=", StringComparison.OrdinalIgnoreCase))
    {
        cliHostName = arg["--RabbitMQ:HostName=".Length..];
    }
    else
    {
        positionalArgs.Add(arg);
    }
}

var hostName = !string.IsNullOrWhiteSpace(cliHostName)
    ? cliHostName
    : Environment.GetEnvironmentVariable("RabbitMQ__HostName");
if (string.IsNullOrWhiteSpace(hostName))
{
    hostName = "localhost";
}

var factory = new ConnectionFactory
{
    HostName = hostName,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: new Dictionary<string, object?> { ["x-max-priority"] = 3 });

// Mode gui thong diep hong (JSON loi) hoac du lieu khong hop le de kiem thu NACK requeue=false
if (positionalArgs.Count > 0 && positionalArgs[0].Equals("hong", StringComparison.OrdinalIgnoreCase))
{
    const string malformedJson = "{ day-khong-phai-json";
    var badBody = Encoding.UTF8.GetBytes(malformedJson);
    var badProps = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = "INVALID-JSON",
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: badProps,
        body: badBody);

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui thong diep JSON hong ({badBody.Length} byte): {malformedJson}");
    return;
}

if (positionalArgs.Count > 0 && positionalArgs[0].Equals("invalid-data", StringComparison.OrdinalIgnoreCase))
{
    var invalidMessage = new TaskMessage(
        TaskId: "",
        Description: "",
        Priority: 1,
        CreatedAt: DateTimeOffset.UtcNow);

    var invalidBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(invalidMessage));
    var invalidProps = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = "INVALID-DATA",
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: invalidProps,
        body: invalidBody);

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui thong diep du lieu rong/khong hop le ({invalidBody.Length} byte)");
    return;
}

var count = 5;
if (positionalArgs.Count > 0 && int.TryParse(positionalArgs[0], out var parsedCount) && parsedCount > 0)
{
    count = parsedCount;
}

var taskLabel = positionalArgs.Count > 1 && !string.IsNullOrWhiteSpace(positionalArgs[1])
    ? positionalArgs[1]
    : "Cham bai";

var priority = 1;
if (positionalArgs.Count > 2 && int.TryParse(positionalArgs[2], out var parsedPriority))
{
    priority = Math.Clamp(parsedPriority, 1, 3);
}

var simulateTransientError = taskLabel.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase);

for (var i = 1; i <= count; i++)
{
    var message = new TaskMessage(
        TaskId: $"TASK-{i:0000}",
        Description: $"{taskLabel} {i}",
        Priority: priority,
        CreatedAt: DateTimeOffset.UtcNow,
        SimulateTransientError: simulateTransientError);

    var json = JsonSerializer.Serialize(message);
    var body = Encoding.UTF8.GetBytes(json);

    var properties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = message.TaskId,
        Persistent = true,
        Priority = (byte)message.Priority
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: properties,
        body: body);

    Console.WriteLine(
        $"[{DateTime.Now:HH:mm:ss.fff}] Da gui {message.TaskId}: {message.Description} (priority={message.Priority}, {body.Length} byte)");
}

Console.WriteLine($"Xong. Da dua {count} cong viec vao '{QueueNames.TaskQueue}' tai {hostName}. Khong cho ai xu ly!");
