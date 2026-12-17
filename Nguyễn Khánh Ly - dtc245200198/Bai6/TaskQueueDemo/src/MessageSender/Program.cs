
using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

// 1. Lấy tham số từ dòng lệnh
int count = args.Length > 0 && int.TryParse(args[0], out var n)
    ? n : 5;

string taskName = args.Length > 1
    ? string.Join(" ", args.Skip(1))
    : "Cham bai";

// 2. Kết nối RabbitMQ
var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName")
               ?? "localhost";

var factory = new ConnectionFactory
{
    HostName = hostName
};

await using var connection =
    await factory.CreateConnectionAsync("MessageSender");

await using var channel =
    await connection.CreateChannelAsync();

// 3. Khai báo hàng đợi
await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null
);

Console.WriteLine($"Da ket noi RabbitMQ tai {hostName}");
Console.WriteLine($"Dang gui {count} cong viec...");

// 4. Gửi thông điệp
for (int i = 1; i <= count; i++)
{
    var message = new TaskMessage(
        TaskId: $"TASK-{i:0000}",
        TaskName: $"{taskName} {i}",
        Priority: 1,
        CreatedAt: DateTimeOffset.UtcNow
    );

    var body = Encoding.UTF8.GetBytes(
        JsonSerializer.Serialize(message)
    );

    var properties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = message.TaskId,
        Persistent = true
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: properties,
        body: body
    );

    Console.WriteLine(
        $"Da gui {message.TaskId}: {message.TaskName} ({body.Length} byte)"
    );
}

Console.WriteLine(
    $"Xong. Da dua {count} cong viec vao '{QueueNames.TaskQueue}' tai {hostName}."
);
