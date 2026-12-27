using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

int count = args.Length > 0 && int.TryParse(args[0], out var parsedCount) && parsedCount > 0
    ? parsedCount
    : 5;

string taskPrefix = args.Length > 1 && !string.IsNullOrWhiteSpace(args[1])
    ? args[1].Trim()
    : "Task";

int priority = args.Length > 2 && int.TryParse(args[2], out var parsedPriority)
    ? parsedPriority
    : 1;

if (priority < 1 || priority > 3)
{
    Console.WriteLine($"Priority khong hop le ({priority}), chi chap nhan tu 1 den 3. Su dung mac dinh Priority = 1.");
    priority = 1;
}

string hostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";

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

Console.WriteLine($"[MessageSender] Ket noi RabbitMQ ({hostName}), gui {count} cong viec vao queue '{QueueNames.TaskQueue}' (Priority={priority})...");

for (int i = 1; i <= count; i++)
{
    var taskId = $"TASK-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{i:D3}-{Guid.NewGuid().ToString("N")[..6]}";
    var properties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = taskId,
        Persistent = true
    };

    byte[] body;
    if (string.Equals(taskPrefix, "bad-json", StringComparison.OrdinalIgnoreCase))
    {
        var invalidJson = $"{{ invalid json for {taskId}";
        body = Encoding.UTF8.GetBytes(invalidJson);
        Console.WriteLine($"[MessageSender] -> Gui thong diep JSON loi: TaskId={taskId}");
    }
    else
    {
        var message = new TaskMessage(
            TaskId: taskId,
            TaskName: $"{taskPrefix}-{i}",
            Priority: priority,
            CreatedAt: DateTimeOffset.UtcNow
        );

        var json = JsonSerializer.Serialize(message);
        body = Encoding.UTF8.GetBytes(json);
        Console.WriteLine($"[MessageSender] -> Da gui: TaskId={message.TaskId}, TaskName={message.TaskName}, Priority={message.Priority}, CreatedAt={message.CreatedAt:O}");
    }

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: properties,
        body: body);
}

Console.WriteLine($"[MessageSender] Hoan tat gui {count} thong điep.");
