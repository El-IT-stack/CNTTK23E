using Messaging.Contracts;
using RabbitMQ.Client;
using System.Text.Json;

bool broken = args.FirstOrDefault() == "hong";
int count = broken ? 1 : int.Parse(args.FirstOrDefault() ?? "5");
var factory = new ConnectionFactory {
    HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost",
    Port = int.Parse(Environment.GetEnvironmentVariable("RabbitMQ__Port") ?? "25673")
};
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true));
await channel.QueueDeclareAsync(QueueNames.TaskQueue, durable: true, exclusive: false, autoDelete: false);
for (int i = 1; i <= count; i++)
{
    var task = new TaskMessage($"TASK-{i:0000}", $"{args.ElementAtOrDefault(1) ?? "Cham bai"} {i}", 1, DateTimeOffset.UtcNow);
    var body = broken ? "{ abc"u8.ToArray() : JsonSerializer.SerializeToUtf8Bytes(task);
    var props = new BasicProperties { Persistent = true, MessageId = task.TaskId, ContentType = "application/json" };
    await channel.BasicPublishAsync("", QueueNames.TaskQueue, true, props, body);
    Console.WriteLine($"Da gui {task.TaskId}: {(broken ? "JSON hong" : task.TaskName)} ({body.Length} byte)");
}
