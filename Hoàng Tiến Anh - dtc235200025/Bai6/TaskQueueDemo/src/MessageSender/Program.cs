using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var broken = args.FirstOrDefault() == "hong";
var count = 5;
var priority = 1;
if ((!broken && args.Length > 0 && (!int.TryParse(args[0], out count) || count < 1)) ||
    (args.Length > 2 && (!int.TryParse(args[2], out priority) || priority is < 1 or > 3)))
{
    Console.Error.WriteLine("Dung: MessageSender [so-viec > 0] [ten-viec] [priority 1..3] | hong");
    return 1;
}
var factory = new ConnectionFactory { HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost" };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true));
await channel.QueueDeclareAsync(QueueNames.TaskQueue, true, false, false);
for (var i = 1; i <= (broken ? 1 : count); i++)
{
    var task = new TaskMessage($"TASK-{Guid.NewGuid():N}-{i:0000}", $"{(args.Length > 1 ? args[1] : "Cham bai")} {i}", priority, DateTimeOffset.UtcNow);
    var body = Encoding.UTF8.GetBytes(broken ? "{ day-khong-phai-json" : JsonSerializer.Serialize(task));
    await channel.BasicPublishAsync(string.Empty, QueueNames.TaskQueue, true,
        new BasicProperties { Persistent = true, ContentType = "application/json", MessageId = task.TaskId }, body);
    Console.WriteLine($"Da gui {task.TaskId}: {task.TaskName}, priority={priority}, {body.Length} byte");
}
Console.WriteLine("Da gui, khong cho worker xu ly.");
return 0;
