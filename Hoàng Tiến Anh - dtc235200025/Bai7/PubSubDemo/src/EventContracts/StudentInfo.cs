namespace EventContracts;

public static class StudentInfo
{
    public const string FullName = "Hoàng Tiến Anh";
    public const string Mssv = "dtc235200025";
    public static string Last4 => Mssv[^4..];
    public static string Tag => $"[{Mssv}]";
}
