using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

Console.OutputEncoding = Encoding.UTF8;

const string queueName = "demo.tasks";
var workerName = args.Length > 0 ? args[0].Trim() : "TaskProcessor-1";
var hostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
var userName = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "guest";
var password = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? "guest";

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Console.WriteLine($"[{workerName}] Dang dung an toan...");
    cts.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = hostName,
    UserName = userName,
    Password = password,
    ClientProvidedName = $"EduSubmit.{workerName}"
};

await using var connection = await factory.CreateConnectionAsync(cts.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: cts.Token);

await channel.QueueDeclareAsync(
    queue: queueName,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null,
    cancellationToken: cts.Token);

await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: cts.Token);

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var json = Encoding.UTF8.GetString(ea.Body.ToArray());
    try
    {
        var task = JsonSerializer.Deserialize<DemoTaskMessage>(json);
        if (task is null)
        {
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
            return;
        }

        var tag = ea.Redelivered ? "[GIAO LAI] " : string.Empty;
        Console.WriteLine($"[{workerName}] {tag}Nhan #{task.Order}: {task.TaskId} - {task.Title}");
        await Task.Delay(TimeSpan.FromSeconds(1), cts.Token);
        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
        Console.WriteLine($"[{workerName}] [ACK] Xong #{task.Order} ({task.TaskId})");
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"[{workerName}] [NACK requeue=false] JSON loi: {ex.Message}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
    }
};

await channel.BasicConsumeAsync(queue: queueName, autoAck: false, consumer: consumer, cancellationToken: cts.Token);
Console.WriteLine($"[{workerName}] Dang lang nghe hang doi '{queueName}' (autoAck=false, prefetch=1). Nhan Ctrl+C de dung.");

try { await Task.Delay(Timeout.Infinite, cts.Token); } catch (OperationCanceledException) { }

sealed record DemoTaskMessage(Guid TaskId, int Order, string Title, DateTimeOffset CreatedAt);
