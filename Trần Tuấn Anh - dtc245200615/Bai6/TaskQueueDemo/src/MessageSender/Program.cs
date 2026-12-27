using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var count = args.Length > 0 && int.TryParse(args[0], out var requestedCount)
    ? requestedCount
    : 5;
var taskName = args.Length > 1 ? string.Join(' ', args.Skip(1)) : "Cham bai";

if (count < 1)
{
    Console.Error.WriteLine("So luong cong viec phai lon hon 0.");
    return 1;
}

var factory = new ConnectionFactory { HostName = hostName };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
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
        TaskId: $"TASK-{index:0000}",
        TaskName: $"{taskName} {index}",
        Priority: 1,
        CreatedAt: DateTimeOffset.UtcNow);

    // The json-loi mode intentionally publishes invalid JSON for the PT2 experiment.
    var body = taskName.Equals("json-loi", StringComparison.OrdinalIgnoreCase)
        ? Encoding.UTF8.GetBytes("{")
        : Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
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
        body: body,
        cancellationToken: CancellationToken.None);

    Console.WriteLine($"Da gui {message.TaskId}: {message.TaskName} ({body.Length} byte)");
}

Console.WriteLine($"Da dua {count} cong viec vao '{QueueNames.TaskQueue}' tai {hostName}.");
return 0;
