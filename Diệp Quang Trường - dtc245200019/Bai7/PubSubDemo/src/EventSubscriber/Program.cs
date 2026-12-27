// ===== Bai 7 - PI 7.2: EventSubscriber = BEN DANG KY (Ma nguon 7.3 + 7.5 + 7.6) =====
// Moi subscriber tu tao HANG DOI RIENG roi bind vao exchange theo mau (pattern)
// -> moi subscriber nhan BAN SAO su kien, khong tranh nhau nhu Bai 6.
// Cach chay (moi lenh mot cua so):
//   dotnet run --project src/EventSubscriber -- "order.*"
//   dotnet run --project src/EventSubscriber -- "user.*"
//   dotnet run --project src/EventSubscriber -- "#"
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var bindingPattern = args.Length > 0 ? args[0] : "order.*";
var enableDedup = !(args.Length > 1 && args[1] == "--no-dedup");

var factory = new ConnectionFactory
{
    HostName = hostName,
    ClientProvidedName = $"EventSubscriber-{bindingPattern}-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

// Buoc 1: khai bao topic exchange (giong ben publisher, ai chay truoc cung duoc)
await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false,
    arguments: null);

// Buoc 2: tao hang doi RIENG cho subscriber nay (tam thoi: tu xoa khi subscriber tat)
var queueName = $"demo.subscriber.{bindingPattern.Replace("*", "star").Replace("#", "hash")}";
await channel.QueueDeclareAsync(
    queue: queueName,
    durable: false,
    exclusive: true,
    autoDelete: true,
    arguments: null);

// Buoc 3: bind hang doi vao exchange voi mau dinh tuyen
await channel.QueueBindAsync(
    queue: queueName,
    exchange: EventNames.Exchange,
    routingKey: bindingPattern,
    arguments: null);

Console.WriteLine($"{StudentInfo.Tag} Subscriber dang lang nghe: exchange={EventNames.Exchange}, pattern={bindingPattern}");
Console.WriteLine($"{StudentInfo.Tag} Queue: {queueName}");
if (!enableDedup)
    Console.WriteLine($"{StudentInfo.Tag} [PT4b] Che do KHONG chong trung (tuong duong da comment khoi TryAdd)");

// Ma nguon 7.6: kho EventId da xu ly (trong bo nho - tat tien trinh la mat)
var processedIds = new ConcurrentDictionary<string, byte>();

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, eventArgs) =>
{
    var json = Encoding.UTF8.GetString(eventArgs.Body.Span);
    var evt = JsonSerializer.Deserialize<DemoEvent>(json); // truong la (Priority) bi bo qua

    if (evt is null)
    {
        await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    // Idempotency: EventId da gap -> bo qua nhung VAN ack (de RabbitMQ xoa tin)
    if (enableDedup && !processedIds.TryAdd(evt.EventId, 0))
    {
        Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Bo qua trung lap: {evt.EventId}");
        await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
        return;
    }

    Console.WriteLine(
        $"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Nhan: {evt.EventId} [{eventArgs.RoutingKey}] v{evt.Version} - {evt.Message}");

    await Task.Delay(TimeSpan.FromMilliseconds(500)); // gia lap thoi gian xu ly
    await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: queueName,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"{StudentInfo.Tag} Nhan Ctrl+C de dung.");
await Task.Delay(Timeout.InfiniteTimeSpan);
