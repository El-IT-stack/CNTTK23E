namespace EventContracts;
public static class StudentInfo
{
    public const string Mssv = "dtc245200851";
    public static string Last4 => Mssv[^4..];
    public static string Tag => $"[{Mssv}]";
}
public static class EventNames { public const string Exchange = "demo.events"; }
public static class RoutingKeys
{
    public const string OrderCreated="order.created", OrderPaid="order.paid", OrderShipped="order.shipped",
        UserRegistered="user.registered", UserUpdated="user.updated";
    public static readonly string[] All=[OrderCreated,OrderPaid,OrderShipped,UserRegistered,UserUpdated];
}
public sealed record DemoEvent(string EventId,string EventType,string Message,string Version,DateTimeOffset Timestamp);
public static class Broker
{
    public static string Host => Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";
    public static int Port => int.TryParse(Environment.GetEnvironmentVariable("RabbitMQ__Port"),out var p) ? p : 5674;
}
