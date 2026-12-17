using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";

if (args.Length > 0 && args[0].Equals("hong", StringComparison.OrdinalIgnoreCase))
{
    await PublishMalformedMessageAsync(hostName);
    return;
}

if (!TryReadArguments(args, out var count, out var taskPrefix, out var priority, out var error))
{
    Console.Error.WriteLine(error);
    Environment.ExitCode = 2;
    return;
}

var factory = new ConnectionFactory
{
    HostName = hostName,
    AutomaticRecoveryEnabled = true,
    NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

for (var index = 1; index <= count; index++)
{
    var message = new TaskMessage(
        $"TASK-{index:0000}",
        BuildTaskName(taskPrefix, index),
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

    Console.WriteLine($"Da gui {message.TaskId}: {message.TaskName} (uu tien {message.Priority})");
}

Console.WriteLine($"Da gui {count} cong viec vao queue {QueueNames.TaskQueue}.");

static bool TryReadArguments(
    string[] arguments,
    out int count,
    out string taskPrefix,
    out int priority,
    out string error)
{
    count = 5;
    taskPrefix = "Cham bai";
    priority = 1;
    error = string.Empty;

    if (arguments.Length > 0 &&
        (!int.TryParse(arguments[0], out count) || count is < 1 or > 1000))
    {
        error = "So luong phai la so nguyen tu 1 den 1000.";
        return false;
    }

    if (arguments.Length > 1 && !string.IsNullOrWhiteSpace(arguments[1]))
    {
        taskPrefix = arguments[1];
    }

    if (arguments.Length > 2 &&
        (!int.TryParse(arguments[2], out priority) || priority is < 1 or > 3))
    {
        error = "Priority chi nhan 1, 2 hoac 3.";
        return false;
    }

    if (arguments.Length > 3)
    {
        error = "Cu phap: MessageSender [so-luong] [ten-viec] [priority] hoac MessageSender hong.";
        return false;
    }

    return true;
}

static string BuildTaskName(string prefix, int index) =>
    prefix.Equals("Cham bai", StringComparison.OrdinalIgnoreCase)
        ? $"Cham bai {index}"
        : $"{prefix} {index}";

static async Task PublishMalformedMessageAsync(string hostName)
{
    var factory = new ConnectionFactory { HostName = hostName };
    await using var connection = await factory.CreateConnectionAsync();
    await using var channel = await connection.CreateChannelAsync();
    await channel.QueueDeclareAsync(
        queue: QueueNames.TaskQueue,
        durable: true,
        exclusive: false,
        autoDelete: false,
        arguments: null);

    var properties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = $"BROKEN-{Guid.NewGuid():N}",
        Persistent = true
    };
    var body = Encoding.UTF8.GetBytes("{ json-hong: ");
    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: properties,
        body: body);
    Console.WriteLine("Da gui mot JSON hong de kiem thu NACK requeue=false.");
}
