namespace EventContracts;

public static class StudentInfo
{
    public const string Mssv = "DTC245200711";
    public const string Name = "Thào A Chả";
    public static string Last4 => Mssv[^4..];
    public static string Tag => $"[{Mssv}]";
}

