namespace EventContracts;

public static class StudentInfo
{
    public const string Mssv = "dtc241200006";

    public static string Tag => $"[{Mssv}]";

    public static string NewEventId() =>
        $"EVT-{Mssv[^4..]}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
}
