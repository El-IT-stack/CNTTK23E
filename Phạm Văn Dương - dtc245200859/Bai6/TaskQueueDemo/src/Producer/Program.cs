using System.Text.Json;
using RabbitMQ.Client;

const string queueName = "task_queue";
var taskCount = ParseTaskCount(args);

var factory = new ConnectionFactory
{
    HostName = "localhost",
    UserName = "guest",
    Password = "guest",
    AutomaticRecoveryEnabled = true
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: queueName,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

var properties = new BasicProperties
{
    Persistent = true,
    ContentType = "application/json"
};

for (var index = 1; index <= taskCount; index++)
{
    var workItem = new WorkItem(
        Guid.NewGuid(),
        $"task-{index}",
        500 + (index % 3) * 500,
        DateTimeOffset.UtcNow);

    var body = JsonSerializer.SerializeToUtf8Bytes(workItem);

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: queueName,
        mandatory: false,
        basicProperties: properties,
        body: body);

    Console.WriteLine(
        $"[Producer] da gui {workItem.Name} ({workItem.DurationMs} ms) vao {queueName}");
}

Console.WriteLine($"[Producer] da xep {taskCount} thong diep JSON. Nhan Enter de ket thuc.");
Console.ReadLine();

static int ParseTaskCount(string[] args)
    => args.Length > 0 && int.TryParse(args[0], out var count) && count > 0
        ? count
        : 5;

public sealed record WorkItem(
    Guid Id,
    string Name,
    int DurationMs,
    DateTimeOffset CreatedAt);
