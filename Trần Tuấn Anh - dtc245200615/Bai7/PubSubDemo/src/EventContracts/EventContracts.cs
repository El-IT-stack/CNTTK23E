namespace EventContracts;

public static class StudentInfo
{
    public const string Mssv = "dtc245200615";
    public static string Last4 => Mssv[^4..];
    public static string Tag => $"[{Mssv}]";
}

public static class EventNames { public const string Exchange = "demo.events"; }
public static class RoutingKeys
{
    public static readonly string[] All = ["order.created", "order.paid", "order.shipped", "user.registered", "user.updated"];
}
public sealed record DemoEvent(string EventId, string EventType, string Message, string Version, DateTimeOffset Timestamp);
