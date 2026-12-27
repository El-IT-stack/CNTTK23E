using Messaging.Contracts;
using RabbitMQ.Client;
using System.Text;
using System.Text.Json;

var count = args.Length > 0 ? int.Parse(args[0]) : 5;
var taskName = args.Length > 1 ? args[1] : "Cham bai";
var priority = args.Length > 2 ? int.Parse(args[2]) : 1;

if (priority is < 1 or > 3)
{
    Console.WriteLine("Priority phai tu 1 den 3.");
    return;
}

var hostName =
    Environment.GetEnvironmentVariable("RabbitMQ__HostName")
    ?? "localhost";

var port = int.TryParse(
    Environment.GetEnvironmentVariable("RabbitMQ__Port"),
    out var parsedPort
) ? parsedPort : 5672;

var queueName =
    Environment.GetEnvironmentVariable("RabbitMQ__QueueName")
    ?? QueueNames.TaskQueue;

var factory = new ConnectionFactory
{
    HostName = hostName,
    Port = port
};

await using var connection =
    await factory.CreateConnectionAsync();

await using var channel =
    await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: queueName,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null
);

for (int i = 1; i <= count; i++)
{
    var message = new TaskMessage(
        $"TASK-{i:D4}",
        $"{taskName} {i}",
        priority,
        DateTimeOffset.UtcNow
    );

    var json = JsonSerializer.Serialize(message);
    var body = Encoding.UTF8.GetBytes(json);

    var properties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = message.TaskId,
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: queueName,
        mandatory: false,
        basicProperties: properties,
        body: body
    );

    Console.WriteLine(
        $"Da gui {message.TaskId}: {message.TaskName} " +
        $"(uu tien {priority}, {body.Length} byte)"
    );
}

Console.WriteLine(
    $"Xong. Da gui {count} cong viec vao {queueName}."
);