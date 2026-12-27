using System.Text;
using System.Text.Json;
using RabbitMQ.Client;

Console.OutputEncoding = Encoding.UTF8;

const string queueName = "demo.tasks";
var hostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
var userName = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "guest";
var password = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? "guest";

var count = args.Length > 0 && int.TryParse(args[0], out var n) && n > 0 ? n : 5;

var factory = new ConnectionFactory
{
    HostName = hostName,
    UserName = userName,
    Password = password,
    ClientProvidedName = "EduSubmit.MessageSender"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

// Khai báo hàng đợi durable
await channel.QueueDeclareAsync(
    queue: queueName,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

Console.WriteLine($"[MessageSender] Da ket noi RabbitMQ ({hostName}). Gui {count} tac vu vao hang doi '{queueName}'...");

for (var i = 1; i <= count; i++)
{
    var payload = new DemoTaskMessage(
        TaskId: Guid.NewGuid(),
        Order: i,
        Title: $"Tac vu mau #{i}",
        CreatedAt: DateTimeOffset.UtcNow);

    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
    var props = new BasicProperties
    {
        MessageId = payload.TaskId.ToString(),
        ContentType = "application/json",
        DeliveryMode = DeliveryModes.Persistent
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: queueName,
        mandatory: false,
        basicProperties: props,
        body: body);

    Console.WriteLine($"[MessageSender] -> Da gui #{i}: {payload.TaskId} ({payload.Title})");
}

Console.WriteLine("[MessageSender] Hoan tat gui tat ca thong diep.");

sealed record DemoTaskMessage(Guid TaskId, int Order, string Title, DateTimeOffset CreatedAt);
