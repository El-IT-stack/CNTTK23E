using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

// Usage:
//   dotnet run --project src/MessageSender -- 5
//   dotnet run --project src/MessageSender -- 1 tam-thoi
//   dotnet run --project src/MessageSender -- hong
//   dotnet run --project src/MessageSender -- 3 gap 3

if (args.Length > 0 && args[0] is "-h" or "--help")
{
    Console.WriteLine("Cach dung:");
    Console.WriteLine("  dotnet run --project src/MessageSender -- [soLuong|hong] [tenViec] [mucUuTien 1..3]");
    return;
}

var isMalformed = args.Length > 0 && args[0].Equals("hong", StringComparison.OrdinalIgnoreCase);
var count = 5;
if (!isMalformed && args.Length > 0)
{
    if (!int.TryParse(args[0], out count) || count <= 0)
    {
        Console.Error.WriteLine($"So luong khong hop le: '{args[0]}'. Nhap so nguyen duong hoac 'hong'.");
        Environment.ExitCode = 1;
        return;
    }
}

var taskName = (!isMalformed && args.Length > 1 && !string.IsNullOrWhiteSpace(args[1]))
    ? args[1].Trim()
    : "Cham bai";

var hasExplicitPriority = !isMalformed && args.Length > 2;
var priority = 1;
if (hasExplicitPriority)
{
    if (!int.TryParse(args[2], out priority) || priority is < 1 or > 3)
    {
        Console.Error.WriteLine($"Muc uu tien khong hop le: '{args[2]}'. Chi nhan gia tri 1..3.");
        Environment.ExitCode = 1;
        return;
    }
}

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var persistentEnv = Environment.GetEnvironmentVariable("RabbitMQ__Persistent");
var isPersistent = !string.Equals(persistentEnv, "false", StringComparison.OrdinalIgnoreCase);

var factory = new ConnectionFactory { HostName = hostName };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

if (isMalformed)
{
    const string badPayload = "{ day-khong-phai-json";
    var badBody = Encoding.UTF8.GetBytes(badPayload);
    var badProps = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = $"BAD-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
        Persistent = isPersistent
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: badProps,
        body: badBody);

    Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss.fff}] Da gui thong diep hong: {badPayload} ({badBody.Length} byte)");
    Console.WriteLine($"Xong. Da dua 1 thong diep hong vao '{QueueNames.TaskQueue}' tai {hostName}.");
    return;
}

for (var i = 1; i <= count; i++)
{
    var message = new TaskMessage(
        TaskId: $"TASK-{i:0000}",
        TaskName: $"{taskName} {i}",
        Priority: priority,
        CreatedAt: DateTimeOffset.UtcNow);

    var json = JsonSerializer.Serialize(message);
    var body = Encoding.UTF8.GetBytes(json);

    var properties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = message.TaskId,
        Persistent = isPersistent
    };

    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: properties,
        body: body);

    if (hasExplicitPriority)
    {
        Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss.fff}] Da gui {message.TaskId}: {message.TaskName} (uu tien {message.Priority}, {body.Length} byte)");
    }
    else
    {
        Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss.fff}] Da gui {message.TaskId}: {message.TaskName} ({body.Length} byte)");
    }
}

Console.WriteLine($"Xong. Da dua {count} cong viec vao '{QueueNames.TaskQueue}' tai {hostName}. Khong cho ai xu ly!");
