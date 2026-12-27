// ===== Mã nguồn 7.1: Event contract = tên exchange + routing key + cấu trúc dữ liệu sự kiện ===== 
namespace EventContracts; 
 
public static class EventNames 
{ 
    // Topic exchange = "bảng tin" trung tâm, publisher chỉ biết tên này 
    public const string Exchange = "demo.events"; 
} 
 
public static class RoutingKeys 
{ 
    // order.* — mọi sự kiện về đơn hàng 
    public const string OrderCreated = "order.created"; 
    public const string OrderPaid = "order.paid"; 
    public const string OrderShipped = "order.shipped"; 
 
    // user.* — mọi sự kiện về người dùng 
    public const string UserRegistered = "user.registered"; 
    public const string UserUpdated = "user.updated"; 
 
    public static readonly string[] All = 
        [OrderCreated, OrderPaid, OrderShipped, UserRegistered, UserUpdated]; 
} 
 
// Sự kiện = một SỰ THẬT ĐÃ XẢY RA (thì quá khứ: created, paid...), không phải mệnh lệnh. 
public sealed record DemoEvent( 
    string EventId,          // định danh duy nhất -> nền tảng chống xử lý trùng (Bước 7) 
    string EventType,        // thường trùng routing key 
    string Message, 
    string Version,          // phiên bản cấu trúc sự kiện: "1.0", "2.0" 
    DateTimeOffset Timestamp); 