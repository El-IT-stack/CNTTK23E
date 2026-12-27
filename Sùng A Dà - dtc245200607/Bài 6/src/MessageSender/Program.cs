using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var count = args.Length > 0 && int.TryParse(args[0], out var parsedCount) ? parsedCount : 5;
var taskName = args.Length > 1 ? args[1] : "Cham bai";
var priority = args.Length > 2 && int.TryParse(args[2], out var parsedPriority) ? parsedPriority : 1;
if (count < 1 || priority is < 1 or > 3)
{
    Console.Error.WriteLine("Usage: MessageSender [count>=1] [task name] [priority 1..3]");
    return 2;
}

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var factory = new ConnectionFactory { HostName = hostName, AutomaticRecoveryEnabled = true };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(QueueNames.TaskQueue, durable: true, exclusive: false, autoDelete: false);

for (var i = 1; i <= count; i++)
{
    var message = new TaskMessage($"TASK-{i:0000}", $"{taskName} {i}", priority, DateTimeOffset.UtcNow);
    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
    var properties = new BasicProperties { ContentType = "application/json", MessageId = message.TaskId, Persistent = true };
    await channel.BasicPublishAsync(string.Empty, QueueNames.TaskQueue, false, properties, body);
    Console.WriteLine($"Da gui {message.TaskId}: {message.TaskName} (priority={priority})");
}
Console.WriteLine($"Da dua {count} cong viec vao '{QueueNames.TaskQueue}' tai {hostName}. Khong cho xu ly!");
return 0;
