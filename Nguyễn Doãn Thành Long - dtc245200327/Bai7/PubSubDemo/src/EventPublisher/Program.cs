// ===== Bài 7 – PI 7.2: EventPublisher = BÊN PHÁT sự kiện (Mã nguồn 7.2 + 7.4) =====
// Publisher KHÔNG biết ai nhận, KHÔNG khai báo hàng đợi: chỉ gửi vào topic exchange kèm routing key.
// Cách chạy (trong thư mục PubSubDemo):
//   dotnet run --project src/EventPublisher                       -> phát 5 sự kiện (đủ 5 routing key)
//   dotnet run --project src/EventPublisher -- order.created 3    -> phát 3 sự kiện order.created
//   dotnet run --project src/EventPublisher -- order.created.v2   -> routing key 3 cấp (thử * và #)
//   dotnet run --project src/EventPublisher -- dup                -> phát 1 sự kiện HAI LẦN cùng EventId
//   dotnet run --project src/EventPublisher -- v2                 -> phát sự kiện phiên bản 2.0 (thêm trường Priority)
using System.Text;
using System.Text.Json;
using EventContracts;
using RabbitMQ.Client;

var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
var mode = args.Length > 0 ? args[0] : "all";
var count = args.Length > 1 && int.TryParse(args[1], out var n) ? n : 1;

var factory = new ConnectionFactory
{
    HostName = hostName,
    ClientProvidedName = $"EventPublisher-{StudentInfo.Mssv}"   // hiện ở tab Connections của trang quản trị
};

await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

// Mã nguồn 7.2: khai báo topic exchange (idempotent: khai báo lại cùng tham số không lỗi)
await channel.ExchangeDeclareAsync(
    exchange: EventNames.Exchange,
    type: ExchangeType.Topic,
    durable: true,
    autoDelete: false,
    arguments: null);

// EventId = EVT-<4 số cuối MSSV>-<6 ký tự ngẫu nhiên>: mỗi lần chạy, mỗi sinh viên ra mã khác nhau
string NextId() => $"EVT-{StudentInfo.Last4}-{Guid.NewGuid().ToString("N")[..6]}";

switch (mode)
{
    case "all":
        foreach (var key in RoutingKeys.All)
            await PublishAsync(key, NextId(), $"Su kien {key}", "1.0");
        break;

    case "dup":
        // Giả lập RabbitMQ GIAO LẠI (at-least-once): cùng EventId gửi 2 lần
        var id = NextId();
        await PublishAsync(RoutingKeys.OrderPaid, id, "Thanh toan don hang (lan 1)", "1.0");
        await PublishAsync(RoutingKeys.OrderPaid, id, "Thanh toan don hang (lan 2 - TRUNG)", "1.0");
        break;

    case "v2":
        // Tương thích tiến: phiên bản 2.0 THÊM trường Priority, subscriber cũ vẫn đọc được
        await PublishV2Async(RoutingKeys.OrderCreated, NextId());
        break;

    default:
        // mode là một routing key bất kỳ, ví dụ order.created hoặc order.created.v2
        for (var i = 0; i < count; i++)
            await PublishAsync(mode, NextId(), $"Su kien {mode} #{i + 1}", "1.0");
        break;
}

Console.WriteLine($"{StudentInfo.Tag} Xong. Publisher khong biet ai da nhan - do la viec cua exchange.");

// Mã nguồn 7.4: publish sự kiện vào topic exchange với routing key
async Task PublishAsync(string routingKey, string eventId, string message, string version)
{
    var evt = new DemoEvent(eventId, routingKey, message, version, DateTimeOffset.UtcNow);
    await SendAsync(routingKey, evt.EventId, evt.EventType, JsonSerializer.Serialize(evt));
}

async Task PublishV2Async(string routingKey, string eventId)
{
    // Không đổi record DemoEvent: dùng kiểu ẩn danh có thêm trường Priority cho dễ thấy
    var evt = new
    {
        EventId = eventId,
        EventType = routingKey,
        Message = "Don hang moi (phien ban 2.0, co Priority)",
        Version = "2.0",
        Timestamp = DateTimeOffset.UtcNow,
        Priority = "High"
    };
    await SendAsync(routingKey, eventId, routingKey, JsonSerializer.Serialize(evt));
}

async Task SendAsync(string routingKey, string eventId, string eventType, string json)
{
    var body = Encoding.UTF8.GetBytes(json);
    var properties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = eventId,
        Type = eventType,          // công cụ giám sát đọc được loại sự kiện mà không cần giải mã body
        Persistent = true
    };

    // Khác Bài 6: exchange = tên topic exchange (Bài 6 là string.Empty)
    await channel.BasicPublishAsync(
        exchange: EventNames.Exchange,
        routingKey: routingKey,
        mandatory: false,
        basicProperties: properties,
        body: body);

    Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da phat {eventId} key={routingKey} ({body.Length} byte)");
}
