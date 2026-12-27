using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
try {
bool broken = args.FirstOrDefault() == "hong";
int count = broken ? 1 : args.Length == 0 ? 5 : int.Parse(args[0]);
string name = args.Length > 1 ? args[1] : "Cham bai";
int priority = args.Length > 2 ? int.Parse(args[2]) : 1;
if (count is < 1 or > 1000 || priority is < 1 or > 3) throw new ArgumentException("count 1..1000, priority 1..3");
var factory = new ConnectionFactory { HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost", RequestedConnectionTimeout = TimeSpan.FromSeconds(3) };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true));
await channel.QueueDeclareAsync(QueueNames.TaskQueue, true, false, false);
for (int i=1; i<=count; i++) {
 var task = new TaskMessage($"TASK-{Guid.NewGuid():N}-{i:0000}", $"{name} {i}", priority, DateTimeOffset.UtcNow);
 var body = Encoding.UTF8.GetBytes(broken ? "{ day-khong-phai-json" : JsonSerializer.Serialize(task));
 await channel.BasicPublishAsync("", QueueNames.TaskQueue, true, new BasicProperties { Persistent=true, ContentType="application/json", MessageId=task.TaskId }, body);
 Console.WriteLine($"Da gui {task.TaskId}: {task.TaskName}, priority={priority}, {body.Length} byte");
}
Console.WriteLine($"Da dua {count} viec vao {QueueNames.TaskQueue}; khong cho xu ly.");
} catch (Exception e) { Console.Error.WriteLine(e.Message); Environment.ExitCode=1; }
