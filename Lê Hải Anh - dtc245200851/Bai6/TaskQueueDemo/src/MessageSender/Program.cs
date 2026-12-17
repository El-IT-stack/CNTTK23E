using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var malformed = args.Length > 0 && args[0] == "hong";
var count = 5;
var priority = 1;
if (!malformed && args.Length > 0 && (!int.TryParse(args[0], out count) || count < 1))
{
    Console.Error.WriteLine("So viec phai la so nguyen duong.");
    Environment.ExitCode = 1;
    return;
}
if (args.Length > 2 && (!int.TryParse(args[2], out priority) || priority is < 1 or > 3))
{
    Console.Error.WriteLine("Priority chi nhan 1..3.");
    Environment.ExitCode = 1;
    return;
}
var taskName = args.Length > 1 ? args[1] : "Cham bai";
var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var factory = new ConnectionFactory { HostName = hostName };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync(
    new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));
await channel.QueueDeclareAsync(QueueNames.TaskQueue, durable: true,
    exclusive: false, autoDelete: false, arguments: null);

if (malformed)
{
    await channel.BasicPublishAsync(string.Empty, QueueNames.TaskQueue, mandatory: true,
        basicProperties: new BasicProperties { ContentType = "application/json", Persistent = true },
        body: Encoding.UTF8.GetBytes("{ day-khong-phai-json"));
    Console.WriteLine("Da gui thong diep hong de thu nack requeue=false.");
    return;
}
for (var i = 1; i <= count; i++)
{
    var message = new TaskMessage($"TASK-{i:0000}", $"{taskName} {i}", priority, DateTimeOffset.UtcNow);
    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
    await channel.BasicPublishAsync(string.Empty, QueueNames.TaskQueue, mandatory: true,
        basicProperties: new BasicProperties
        {
            ContentType = "application/json", MessageId = message.TaskId, Persistent = true
        }, body: body);
    Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss.fff}] Da gui {message.TaskId}: {message.TaskName} (uu tien {priority}, {body.Length} byte)");
}
Console.WriteLine($"Xong. Da dua {count} cong viec vao '{QueueNames.TaskQueue}' tai {hostName}. Khong cho ai xu ly!");
