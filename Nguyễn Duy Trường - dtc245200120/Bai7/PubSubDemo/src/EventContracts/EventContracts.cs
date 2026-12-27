// Event contract = ten exchange + routing key + cau truc du lieu su kien
namespace EventContracts;

public static class EventNames
{
    // Topic exchange trung tam, publisher chi biet ten nay
    public const string Exchange = "demo.events";
}

public static class RoutingKeys
{
    // order.* - moi su kien ve don hang
    public const string OrderCreated = "order.created";
    public const string OrderPaid = "order.paid";
    public const string OrderShipped = "order.shipped";

    // user.* - moi su kien ve nguoi dung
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

// Su kien = mot su that da xay ra (thi qua khu: created, paid...), khong phai menh lenh.
public sealed record DemoEvent(
    string EventId,
    string EventType,
    string Message,
    string Version,
    DateTimeOffset Timestamp);
