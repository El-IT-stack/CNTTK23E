namespace EventContracts;

public static class StudentInfo
{
    public const string Mssv = "dtc245200041"; // SỬA THÀNH MSSV CỦA BẠN
    public static string Last4 => Mssv[^4..];
    public static string Tag => $"[{Mssv}]";
}