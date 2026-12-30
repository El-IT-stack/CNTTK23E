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
    [
        OrderCreated,
        OrderPaid,
        OrderShipped,
        UserRegistered,
        UserUpdated
    ];
}

public sealed record DemoEvent(
    string EventId,
    string EventType,
    string Message,
    string Version,
    DateTimeOffset Timestamp);

/// <summary>
/// Phiên bản 2.0 bổ sung trường Priority để kiểm chứng tương thích ngược (backward compatibility).
/// Subscriber cũ deserialize về DemoEvent vẫn đọc được mà không lỗi.
/// </summary>
public sealed record DemoEventV2(
    string EventId,
    string EventType,
    string Message,
    string Version,
    DateTimeOffset Timestamp,
    string Priority);
