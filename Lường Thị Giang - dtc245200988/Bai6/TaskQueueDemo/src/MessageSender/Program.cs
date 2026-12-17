using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

var factory = new ConnectionFactory
{
    HostName = "localhost"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

var taskId = args.Length > 0 ? args[0] : "TASK-0001";
var taskName = args.Length > 1 ? args[1] : "Cham bai 1";
var priority = args.Length > 2 ? int.Parse(args[2]) : 1;

var message = new TaskMessage(taskId, taskName, Priority: priority);
var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));

var props = new BasicProperties
{
    ContentType = "application/json",
    MessageId = message.TaskId,
    Persistent = true
};

await channel.BasicPublishAsync(
    exchange: string.Empty,
    routingKey: QueueNames.TaskQueue,
    mandatory: false,
    basicProperties: props,
    body: body);

Console.WriteLine($"Da gui {message.TaskId}: {message.TaskName} (uu tien {message.Priority})");