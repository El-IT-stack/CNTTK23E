// ===== Mã nguồn 7.1: Event contract = tên exchange + routing key + cấu trúc dữ liệu sự kiện =====
namespace EventContracts;

public static class EventNames
{
    public const string Exchange = "demo.events";
}

public static class RoutingKeys
{
    public const string OrderCreated = "order.created";
    public const string OrderPaid = "order.paid";
    public const string OrderShipped = "order.shipped";
    public const string UserRegistered = "user.registered";
    public const string UserUpdated = "user.updated";

    public static readonly string[] All =
        [OrderCreated, OrderPaid, OrderShipped, UserRegistered, UserUpdated];
}

public sealed record DemoEvent(
    string EventId,
    string EventType,
    string Message,
    string Version,
    DateTimeOffset Timestamp);
