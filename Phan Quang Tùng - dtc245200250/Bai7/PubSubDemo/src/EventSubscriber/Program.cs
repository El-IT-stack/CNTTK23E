// ===== Bài 7 – PI 7.2: EventSubscriber = BÊN ĐĂNG KÝ (Mã nguồn 7.3 + 7.5 + 7.6) =====
// Mỗi subscriber tự tạo HÀNG ĐỢI RIÊNG rồi bind vào exchange theo mẫu (pattern)
// -> mỗi subscriber nhận BẢN SAO sự kiện, không tranh nhau như Bài 6.
// Cách chạy (mỗi lệnh một cửa sổ):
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

var factory = new ConnectionFactory
{
    HostName = hostName,
    ClientProvidedName = $"EventSubscriber-{bindingPattern}-{StudentInfo.Mssv}"
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

// Bước 1: khai báo topic exchange (giống bên publisher, ai chạy trước cũng được)
await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false,
    arguments: null);

// Bước 2: tạo hàng đợi RIÊNG cho subscriber này (tạm thời: tự xóa khi subscriber tắt)
var queueName = $"demo.subscriber.{bindingPattern.Replace("*", "star").Replace("#", "hash")}";
await channel.QueueDeclareAsync(
    queue: queueName,
    durable: false,
    exclusive: true,
    autoDelete: true,
    arguments: null);

// Bước 3: bind hàng đợi vào exchange với mẫu định tuyến
await channel.QueueBindAsync(
    queue: queueName,
    exchange: EventNames.Exchange,
    routingKey: bindingPattern,
    arguments: null);

Console.WriteLine($"{StudentInfo.Tag} Subscriber dang lang nghe: exchange={EventNames.Exchange}, pattern={bindingPattern}");
Console.WriteLine($"{StudentInfo.Tag} Queue: {queueName}");

// Mã nguồn 7.6: kho EventId đã xử lý (trong bộ nhớ – tắt tiến trình là mất)
var processedIds = new ConcurrentDictionary<string, byte>();

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, eventArgs) =>
{
    var json = Encoding.UTF8.GetString(eventArgs.Body.Span);
    var evt = JsonSerializer.Deserialize<DemoEvent>(json);   // trường lạ (Priority) bị bỏ qua

    if (evt is null)
    {
        await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    // Idempotency: EventId đã gặp -> bỏ qua nhưng VẪN ack (để RabbitMQ xóa tin)
    if (!processedIds.TryAdd(evt.EventId, 0))
    {
        Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Bo qua trung lap: {evt.EventId}");
        await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
        return;
    }

    Console.WriteLine(
        $"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Nhan: {evt.EventId} [{eventArgs.RoutingKey}] v{evt.Version} - {evt.Message}");

    await Task.Delay(TimeSpan.FromMilliseconds(500));   // giả lập thời gian xử lý
    await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(
    queue: queueName,
    autoAck: false,
    consumer: consumer);

Console.WriteLine($"{StudentInfo.Tag} Nhan Ctrl+C de dung.");
await Task.Delay(Timeout.InfiniteTimeSpan);
