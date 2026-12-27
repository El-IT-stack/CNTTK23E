using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

var pattern = args.Length > 0 ? args[0] : "order.*";
// Tùy chọn tiện chạy đối chiếu PT4; đề yêu cầu ảnh sửa cả khối chống trùng bên dưới.
var deduplicate = !args.Contains("--no-dedup");
var factory = new ConnectionFactory
{
    HostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost",
    ClientProvidedName = $"EventSubscriber-{pattern}-{StudentInfo.Mssv}"
};
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();
await channel.ExchangeDeclareAsync(EventNames.Exchange, ExchangeType.Topic, durable: true, autoDelete: false);
var queue = $"demo.subscriber.{pattern.Replace("*", "star").Replace("#", "hash")}";
await channel.QueueDeclareAsync(queue, durable: false, exclusive: true, autoDelete: true);
await channel.QueueBindAsync(queue, EventNames.Exchange, pattern);
await channel.BasicQosAsync(0, 1, false);
var processedIds = new ConcurrentDictionary<string, byte>();
var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, delivery) =>
{
    DemoEvent? evt;
    try { evt = JsonSerializer.Deserialize<DemoEvent>(Encoding.UTF8.GetString(delivery.Body.Span)); }
    catch (JsonException) { evt = null; }
    if (evt is null || string.IsNullOrWhiteSpace(evt.EventId))
    {
        await channel.BasicNackAsync(delivery.DeliveryTag, false, requeue: false);
        return;
    }
    // PT4: comment toàn bộ khối if bên dưới, chạy lại và gửi dup; sau đó khôi phục.
    if (deduplicate && !processedIds.TryAdd(evt.EventId, 0))
    {
        Console.WriteLine($"{StudentInfo.Tag} Bo qua trung lap: {evt.EventId}");
        await channel.BasicAckAsync(delivery.DeliveryTag, false);
        return;
    }
    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Nhan: {evt.EventId} [{delivery.RoutingKey}] v{evt.Version} - {evt.Message}");
    await Task.Delay(500);
    await channel.BasicAckAsync(delivery.DeliveryTag, false);
};
await channel.BasicConsumeAsync(queue, autoAck: false, consumer: consumer);
Console.WriteLine($"{StudentInfo.Tag} Subscriber dang lang nghe: exchange={EventNames.Exchange}, pattern={pattern}");
Console.WriteLine($"{StudentInfo.Tag} Queue: {queue}, dedup={deduplicate}. Ctrl+C de dung.");
await Task.Delay(Timeout.InfiniteTimeSpan);
