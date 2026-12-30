namespace EduSubmit.Contracts;

public static class StudentInfo
{
    public const string FullName = "Hoàng Tiến Anh";
    public const string Mssv = "dtc235200025";
    public static int SubmissionIdBase => int.Parse(Mssv[^4..]) * 100;
    public static string Tag => $"[{Mssv}]";
}
