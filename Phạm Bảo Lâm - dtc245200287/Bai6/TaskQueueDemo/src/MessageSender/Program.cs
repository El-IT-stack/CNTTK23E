using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var factory = new ConnectionFactory { HostName = hostName };
var (count, priority, mode) = ParseArguments(args);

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
    var taskName = mode switch
    {
        "tam-thoi" => $"tam-thoi-{index}",
        "hong" => $"Task {index}",
        _ => $"Task {index}"
    };
    var message = new TaskMessage(
        Guid.NewGuid().ToString("N"),
        taskName,
        priority,
        DateTimeOffset.UtcNow);
    var body = mode == "hong"
        ? Encoding.UTF8.GetBytes("this is not valid JSON")
        : JsonSerializer.SerializeToUtf8Bytes(message);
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
    Console.WriteLine($"Sent {message.TaskId}: {taskName}, priority={priority}");
}

static (int Count, int Priority, string? Mode) ParseArguments(string[] arguments)
{
    var count = 5;
    var priority = 1;
    string? mode = null;

    for (var index = 0; index < arguments.Length; index++)
    {
        switch (arguments[index])
        {
            case "--count" when index + 1 < arguments.Length &&
                                int.TryParse(arguments[++index], out var parsedCount) &&
                                parsedCount > 0:
                count = parsedCount;
                break;
            case "--priority" when index + 1 < arguments.Length &&
                                   int.TryParse(arguments[++index], out var parsedPriority) &&
                                   parsedPriority is >= 1 and <= 3:
                priority = parsedPriority;
                break;
            case "tam-thoi":
            case "hong":
                mode = arguments[index];
                break;
            default:
                throw new ArgumentException(
                    $"Invalid argument '{arguments[index]}'. Use --count N, --priority 1..3, tam-thoi, or hong.");
        }
    }

    return (count, priority, mode);
}
