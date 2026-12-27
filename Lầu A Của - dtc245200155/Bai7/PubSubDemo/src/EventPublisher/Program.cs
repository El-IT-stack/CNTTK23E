using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;

Console.OutputEncoding = Encoding.UTF8;

var hostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
var userName = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? "guest";
var password = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? "guest";

Console.WriteLine($"[EventPublisher] SV: {StudentInfo.FullName} | MSSV: {StudentInfo.Mssv} | RoutingKeys: {RoutingKeys.All.Length}");

var factory = new ConnectionFactory
{
    HostName = hostName,
    UserName = userName,
    Password = password,
    ClientProvidedName = StudentInfo.ClientName("EventPublisher")
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

// Chế độ kiểm thử Bước 3: cố ý khai báo sai loại exchange (direct thay vì topic) để quan sát 406 PRECONDITION_FAILED
if (args.Length > 0 && args[0].Equals("--wrong-exchange-type", StringComparison.OrdinalIgnoreCase))
{
    Console.WriteLine($"[EventPublisher] Dang khai bao sai loai exchange '{EventNames.Exchange}' (direct thay vi topic)...");
    await channel.ExchangeDeclareAsync(
        exchange: EventNames.Exchange,
        type: ExchangeType.Direct,
        durable: true,
        autoDelete: false);
    return;
}

// Khai báo Topic Exchange durable
await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false);

Console.WriteLine($"[EventPublisher] Da ket noi '{hostName}' ({StudentInfo.ClientName("EventPublisher")}), Topic Exchange = '{EventNames.Exchange}'.");

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var mode = args.Length > 0 ? args[0].Trim() : "default";

if (mode.Equals("default", StringComparison.OrdinalIgnoreCase))
{
    // Chế độ mặc định: phát đủ 5 sự kiện theo đúng thứ tự
    var events = new (string RoutingKey, string Message)[]
    {
        (RoutingKeys.OrderCreated, $"Don hang moi tao boi {StudentInfo.Mssv}"),
        (RoutingKeys.OrderPaid, $"Don hang da thanh toan ({StudentInfo.Mssv})"),
        (RoutingKeys.OrderShipped, $"Don hang da giao van chuyen ({StudentInfo.Mssv})"),
        (RoutingKeys.UserRegistered, $"Sinh vien {StudentInfo.Mssv} dang ky tai khoan"),
        (RoutingKeys.UserUpdated, $"Sinh vien {StudentInfo.Mssv} cap nhat ho so")
    };

    foreach (var (rk, msg) in events)
    {
        var evt = new DemoEvent(
            EventId: StudentInfo.NewEventId("evt"),
            EventType: rk,
            Message: msg,
            Version: "1.0",
            Timestamp: DateTimeOffset.UtcNow);
        await PublishAsync(channel, rk, evt, evt.EventId, jsonOptions);
    }
}
else if (mode.Equals("dup", StringComparison.OrdinalIgnoreCase))
{
    // Chế độ dup: phát CÙNG EventId hai lần để kiểm tra chống xử lý trùng (PT4)
    var sharedEventId = StudentInfo.NewEventId("dup");
    var evt = new DemoEvent(
        EventId: sharedEventId,
        EventType: RoutingKeys.OrderCreated,
        Message: $"Su kien kiem thu trung lap tu {StudentInfo.Mssv}",
        Version: "1.0",
        Timestamp: DateTimeOffset.UtcNow);

    Console.WriteLine($"[EventPublisher] Che do DUP: gui cung EventId = {sharedEventId} 2 lan...");
    await PublishAsync(channel, RoutingKeys.OrderCreated, evt, sharedEventId, jsonOptions);
    await PublishAsync(channel, RoutingKeys.OrderCreated, evt, sharedEventId, jsonOptions);
}
else if (mode.Equals("v2", StringComparison.OrdinalIgnoreCase))
{
    // Chế độ v2: gửi phiên bản 2.0 bổ sung trường Priority (kiểm chứng tương thích ngược)
    var evtV2 = new DemoEventV2(
        EventId: StudentInfo.NewEventId("v2"),
        EventType: RoutingKeys.OrderCreated,
        Message: $"Su kien phien ban 2.0 co them Priority tu {StudentInfo.Mssv}",
        Version: "2.0",
        Timestamp: DateTimeOffset.UtcNow,
        Priority: "High");

    Console.WriteLine($"[EventPublisher] Che do V2: gui DemoEventV2 (Version=2.0, Priority={evtV2.Priority})...");
    await PublishAsync(channel, RoutingKeys.OrderCreated, evtV2, evtV2.EventId, jsonOptions);
}
else
{
    // Chế độ routing key tùy chọn và số lượng: vd "order.created 3" hoặc "order.created.v2"
    var routingKey = mode;
    var count = args.Length > 1 && int.TryParse(args[1], out var n) && n > 0 ? n : 1;

    for (var i = 1; i <= count; i++)
    {
        var evt = new DemoEvent(
            EventId: StudentInfo.NewEventId("custom"),
            EventType: routingKey,
            Message: $"Su kien tuy chon #{i}/{count} ({routingKey}) tu {StudentInfo.Mssv}",
            Version: "1.0",
            Timestamp: DateTimeOffset.UtcNow);
        await PublishAsync(channel, routingKey, evt, evt.EventId, jsonOptions);
    }
}

Console.WriteLine("[EventPublisher] Hoan tat phat su kien.");

static async Task PublishAsync<T>(
    IChannel channel,
    string routingKey,
    T payload,
    string eventId,
    JsonSerializerOptions jsonOptions)
{
    var json = JsonSerializer.Serialize(payload, jsonOptions);
    var body = Encoding.UTF8.GetBytes(json);

    var props = new BasicProperties
    {
        MessageId = eventId,
        ContentType = "application/json",
        DeliveryMode = DeliveryModes.Persistent
    };

    await channel.BasicPublishAsync(
        exchange: EventNames.Exchange,
        routingKey: routingKey,
        mandatory: false,
        basicProperties: props,
        body: body);

    Console.WriteLine($"[EventPublisher] -> Phat [{routingKey}] | EventId={eventId} | JSON={json}");
}
