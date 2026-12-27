using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

Console.OutputEncoding = Encoding.UTF8;

var pattern = args.Length > 0 && !args[0].StartsWith("--") ? args[0].Trim() : "#";
var bindOnly = args.Contains("--bind-only", StringComparer.OrdinalIgnoreCase);

string? customQueue = null;
for (var i = 0; i < args.Length - 1; i++)
{
    if (args[i].Equals("--queue", StringComparison.OrdinalIgnoreCase))
        customQueue = args[i + 1].Trim();
}

var hostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
var userName = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "guest";
var password = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? "guest";

var subLabel = $"Sub[{pattern}]";
var clientProvidedName = StudentInfo.ClientName($"EventSubscriber-{pattern}");

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Console.WriteLine($"[{subLabel}] Dang dung an toan...");
    cts.Cancel();
};

var factory = new ConnectionFactory
{
    HostName = hostName,
    UserName = userName,
    Password = password,
    ClientProvidedName = clientProvidedName
};

await using var connection = await factory.CreateConnectionAsync(cts.Token);
await using var channel = await connection.CreateChannelAsync(cancellationToken: cts.Token);

await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false,
    cancellationToken: cts.Token);

// Mỗi Subscriber có hàng đợi riêng: tạm thời, exclusive = true, autoDelete = true
var queueDeclare = await channel.QueueDeclareAsync(
    queue: customQueue ?? string.Empty,
    durable: false,
    exclusive: true,
    autoDelete: true,
    arguments: null,
    cancellationToken: cts.Token);

var queueName = queueDeclare.QueueName;

await channel.QueueBindAsync(
    queue: queueName,
    exchange: EventNames.Exchange,
    routingKey: pattern,
    arguments: null,
    cancellationToken: cts.Token);

Console.WriteLine(
    $"[{subLabel}] SV={StudentInfo.Mssv} | Client={clientProvidedName} | Queue='{queueName}' | Bind='{pattern}' -> '{EventNames.Exchange}'");

if (bindOnly)
{
    Console.WriteLine($"[{subLabel}] Che do --bind-only (Consumers = 0): chi tao queue + binding, chua nhan tin. Nhan Ctrl+C de dung.");
    try { await Task.Delay(Timeout.Infinite, cts.Token); } catch (OperationCanceledException) { }
    return;
}

// Chống xử lý trùng lặp (Idempotency) theo EventId
var processedEvents = new ConcurrentDictionary<string, byte>();
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    PropertyNameCaseInsensitive = true
};
var receivedCount = 0;

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var rawJson = Encoding.UTF8.GetString(ea.Body.ToArray());
    DemoEvent? evt;
    try
    {
        evt = JsonSerializer.Deserialize<DemoEvent>(rawJson, jsonOptions);
        if (evt is null || string.IsNullOrWhiteSpace(evt.EventId))
            throw new JsonException("Thieu EventId trong DemoEvent.");
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"[{subLabel}] [NACK requeue=false] Du lieu khong hop le: {ex.Message}");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    // Khối chống xử lý trùng (PT4 sẽ comment tạm khối này để minh họa xử lý trùng)
    if (!processedEvents.TryAdd(evt.EventId, 0))
    {
        Console.WriteLine($"[{subLabel}] [BO QUA TRUNG] EventId={evt.EventId} da xu ly truoc do -> van ACK de xoa khoi hang doi.");
        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
        return;
    }

    var count = Interlocked.Increment(ref receivedCount);
    Console.WriteLine(
        $"[{subLabel}] #{count} Nhan [{ea.RoutingKey}] | EventId={evt.EventId} | v{evt.Version} | Msg='{evt.Message}'");

    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: queueName,
    autoAck: false,
    consumer: consumer,
    cancellationToken: cts.Token);

Console.WriteLine($"[{subLabel}] Dang lang nghe (autoAck=false)... Nhan Ctrl+C de dung.");
try { await Task.Delay(Timeout.Infinite, cts.Token); } catch (OperationCanceledException) { }
