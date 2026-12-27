// ===== Ma nguon 7.1: Event contract = ten exchange + routing key + cau truc du lieu su kien =====
namespace EventContracts;

public static class EventNames
{
    // Topic exchange = "bang tin" trung tam, publisher chi biet ten nay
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
        [OrderCreated, OrderPaid, OrderShipped, UserRegistered, UserUpdated];
}

// Su kien = mot SU THAT DA XAY RA (thi qua khu: created, paid...), khong phai menh lenh.
public sealed record DemoEvent(
    string EventId,             // dinh danh duy nhat -> nen tang chong xu ly trung (Buoc 7)
    string EventType,           // thuong trung routing key
    string Message,
    string Version,             // phien ban cau truc su kien: "1.0", "2.0"
    DateTimeOffset Timestamp);
